using System.Diagnostics;
using FluentValidation;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Domain.Enums;
using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Application.UseCases;

public sealed class PolicyQuestionService
{
    private const string Refusal = "The indexed policy documents do not contain sufficient evidence to answer this question.";
    private static readonly string[] DecisionTerms = ["approve", "deny", "authorization", "eligible", "eligibility", "covered", "coverage", "qualifies", "qualification", "recommendation", "medical necessity"];
    private readonly IValidator<EvaluatePolicyQuestionRequest> _validator;
    private readonly IPolicySearchService _search;
    private readonly ILanguageModelService _model;
    private readonly IRecommendationService _recommendations;
    private readonly IHumanReviewService _reviews;
    private readonly IQuestionResultRepository _results;
    private readonly IUsageCostCalculator _costs;
    private readonly IAuditService _audit;
    private readonly IClock _clock;

    public PolicyQuestionService(IValidator<EvaluatePolicyQuestionRequest> validator, IPolicySearchService search,
        ILanguageModelService model, IRecommendationService recommendations, IHumanReviewService reviews,
        IQuestionResultRepository results, IUsageCostCalculator costs, IAuditService audit, IClock clock)
    { _validator = validator; _search = search; _model = model; _recommendations = recommendations; _reviews = reviews; _results = results; _costs = costs; _audit = audit; _clock = clock; }

    public async Task<EvaluatePolicyQuestionResult> EvaluateAsync(EvaluatePolicyQuestionRequest request, CancellationToken cancellationToken)
    {
        await _validator.ValidateAndThrowAsync(request, cancellationToken);
        var correlationId = string.IsNullOrWhiteSpace(request.CorrelationId) ? Guid.NewGuid().ToString("N") : request.CorrelationId;
        var total = Stopwatch.StartNew();
        var question = new PolicyQuestion(Guid.NewGuid(), request.Question.Trim(), _clock.UtcNow, request.UserId, correlationId);
        await AuditAsync("QuestionSubmitted", "PolicyQuestion", question.Id, request.UserId, "User", "Question accepted for evaluation.", correlationId, cancellationToken);

        var retrieval = Stopwatch.StartNew();
        var searchResults = await _search.SearchAsync(new PolicySearchRequest(question.Question, request.Jurisdiction, request.PlanType, 5), cancellationToken);
        retrieval.Stop();
        await AuditAsync("RetrievalCompleted", "PolicyQuestion", question.Id, "local-search", "System", $"RetrievedChunkCount={searchResults.Count}", correlationId, cancellationToken);

        var modelTimer = Stopwatch.StartNew();
        var response = await _model.GenerateGroundedResponseAsync(question.Question, searchResults, cancellationToken);
        modelTimer.Stop();
        var lookup = searchResults.ToDictionary(x => x.Chunk.Id, StringComparer.Ordinal);
        if (response.CitationChunkIds.Any(id => !lookup.ContainsKey(id)))
            throw new InvalidOperationException("The model returned a citation that was not present in the retrieval results.");
        var citations = response.CitationChunkIds.Distinct(StringComparer.Ordinal).Select(id => lookup[id].Chunk)
            .Select(c => new Citation(c.PolicyDocumentId, c.DocumentTitle, c.Section, c.PageNumber, c.Id, c.ChunkIndex, c.Content)).ToList();
        var sufficient = response.SufficientEvidence && citations.Count > 0;
        if (response.SufficientEvidence && citations.Count == 0)
            throw new InvalidOperationException("A sufficient-evidence answer must contain at least one valid citation.");
        var answerText = sufficient ? response.Answer : Refusal;
        var missing = sufficient ? response.MissingInformation : response.MissingInformation.Count > 0 ? response.MissingInformation : ["Additional policy evidence is required."];
        var estimatedCost = _costs.EstimateCost(response.ModelName, response.InputTokens, response.OutputTokens);
        total.Stop();
        var answer = new GroundedAnswer(question.Id, answerText, citations, response.Confidence, sufficient, missing,
            response.ModelName, response.ModelVersion, response.PromptVersion, response.InputTokens, response.OutputTokens,
            estimatedCost, retrieval.ElapsedMilliseconds, modelTimer.ElapsedMilliseconds, total.ElapsedMilliseconds);
        await AuditAsync(sufficient ? "GroundedAnswerCreated" : "InsufficientEvidenceReturned", "GroundedAnswer", question.Id,
            "local-deterministic-rag", "System", $"Citations={citations.Count}; SufficientEvidence={sufficient}", correlationId, cancellationToken);

        AuthorizationRecommendation? review = null;
        if (DecisionTerms.Any(term => question.Question.Contains(term, StringComparison.OrdinalIgnoreCase)))
        {
            var draft = await _recommendations.DraftAsync(question, answer, cancellationToken);
            review = await _reviews.CreatePendingReviewAsync(draft with { ReviewStatus = ReviewStatus.Pending }, correlationId, cancellationToken);
            await AuditAsync("RecommendationCreated", "AuthorizationRecommendation", review.Id, "local-deterministic-rag", "System",
                "Draft recommendation created; human review required.", correlationId, cancellationToken);
        }

        var telemetry = new UsageTelemetry(correlationId, Activity.Current?.TraceId.ToString() ?? correlationId,
            answer.ModelName, answer.ModelVersion, answer.PromptVersion, answer.InputTokens, answer.OutputTokens, answer.EstimatedCost,
            searchResults.Count, answer.RetrievalLatencyMilliseconds, answer.ModelLatencyMilliseconds, answer.TotalLatencyMilliseconds,
            review is not null, sufficient);
        var result = new EvaluatePolicyQuestionResult(question, answer, review, telemetry);
        await _results.SaveAsync(result, cancellationToken);
        return result;
    }

    private Task AuditAsync(string action, string type, Guid id, string actor, string role, string details, string correlationId, CancellationToken ct) =>
        _audit.RecordAsync(new AuditEntry(Guid.NewGuid(), correlationId, action, type, id.ToString(), actor, role, _clock.UtcNow, details), ct);
}
