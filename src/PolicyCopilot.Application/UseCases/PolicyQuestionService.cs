using System.Diagnostics;
using FluentValidation;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Domain.Enums;
using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Application.UseCases;

public sealed class PolicyQuestionService
{
    private const string NoAnswerText = "I do not have sufficient policy evidence to answer this question safely.";

    private readonly IValidator<EvaluatePolicyQuestionRequest> _validator;
    private readonly IPolicySearchService _policySearchService;
    private readonly ILanguageModelService _languageModelService;
    private readonly IPolicyDocumentRepository _documentRepository;
    private readonly IRecommendationService _recommendationService;
    private readonly IHumanReviewService _humanReviewService;
    private readonly IQuestionResultRepository _resultRepository;
    private readonly IUsageCostCalculator _usageCostCalculator;
    private readonly IEventPublisher _eventPublisher;
    private readonly IClock _clock;

    public PolicyQuestionService(
        IValidator<EvaluatePolicyQuestionRequest> validator,
        IPolicySearchService policySearchService,
        ILanguageModelService languageModelService,
        IPolicyDocumentRepository documentRepository,
        IRecommendationService recommendationService,
        IHumanReviewService humanReviewService,
        IQuestionResultRepository resultRepository,
        IUsageCostCalculator usageCostCalculator,
        IEventPublisher eventPublisher,
        IClock clock)
    {
        _validator = validator;
        _policySearchService = policySearchService;
        _languageModelService = languageModelService;
        _documentRepository = documentRepository;
        _recommendationService = recommendationService;
        _humanReviewService = humanReviewService;
        _resultRepository = resultRepository;
        _usageCostCalculator = usageCostCalculator;
        _eventPublisher = eventPublisher;
        _clock = clock;
    }

    public async Task<EvaluatePolicyQuestionResult> EvaluateAsync(
        EvaluatePolicyQuestionRequest request,
        CancellationToken cancellationToken)
    {
        await _validator.ValidateAndThrowAsync(request, cancellationToken);

        var totalStopwatch = Stopwatch.StartNew();

        var question = new PolicyQuestion(
            Guid.NewGuid(),
            request.Question,
            _clock.UtcNow,
            request.UserId,
            request.CorrelationId);

        var retrievalStopwatch = Stopwatch.StartNew();
        var chunks = await _policySearchService.SearchAsync(
            new PolicySearchRequest(request.Question, request.Jurisdiction, request.PlanType, 5),
            cancellationToken);
        retrievalStopwatch.Stop();

        var modelStopwatch = Stopwatch.StartNew();
        var modelResponse = await _languageModelService.GenerateGroundedResponseAsync(request.Question, chunks, cancellationToken);
        modelStopwatch.Stop();

        var documentTitles = (await _documentRepository.ListAsync(cancellationToken))
            .ToDictionary(x => x.Id, x => x.Title);

        var citationLookup = chunks.ToDictionary(x => x.Id, x => x);
        var citations = modelResponse.CitationChunkIds
            .Where(citationLookup.ContainsKey)
            .Select(chunkId =>
            {
                var chunk = citationLookup[chunkId];
                documentTitles.TryGetValue(chunk.PolicyDocumentId, out var documentTitle);

                return new Citation(
                    chunk.PolicyDocumentId,
                    documentTitle ?? "Unknown Document",
                    chunk.Section,
                    chunk.PageNumber,
                    chunk.Id,
                    chunk.Content);
            })
            .ToList();

        var hasSufficientEvidence = modelResponse.SufficientEvidence && citations.Count > 0;
        var answerText = hasSufficientEvidence ? modelResponse.Answer : NoAnswerText;
        var missingInformation = hasSufficientEvidence
            ? modelResponse.MissingInformation
            : modelResponse.MissingInformation.Count > 0
                ? modelResponse.MissingInformation
                : new[] { "Additional policy evidence is required." };

        var estimatedCost = _usageCostCalculator.EstimateCost(
            modelResponse.ModelName,
            modelResponse.InputTokens,
            modelResponse.OutputTokens);

        totalStopwatch.Stop();

        var groundedAnswer = new GroundedAnswer(
            question.Id,
            answerText,
            citations,
            modelResponse.Confidence,
            hasSufficientEvidence,
            missingInformation,
            modelResponse.ModelName,
            modelResponse.ModelVersion,
            modelResponse.PromptVersion,
            modelResponse.InputTokens,
            modelResponse.OutputTokens,
            estimatedCost,
            retrievalStopwatch.ElapsedMilliseconds,
            modelStopwatch.ElapsedMilliseconds,
            totalStopwatch.ElapsedMilliseconds);

        var draftRecommendation = await _recommendationService.DraftAsync(question, groundedAnswer, cancellationToken);
        var pendingReview = await _humanReviewService.CreatePendingReviewAsync(
            draftRecommendation with { ReviewStatus = ReviewStatus.Pending },
            request.CorrelationId,
            cancellationToken);

        var telemetry = new UsageTelemetry(
            request.CorrelationId,
            Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N"),
            groundedAnswer.ModelName,
            groundedAnswer.ModelVersion,
            groundedAnswer.PromptVersion,
            groundedAnswer.InputTokens,
            groundedAnswer.OutputTokens,
            groundedAnswer.EstimatedCost,
            groundedAnswer.Citations.Count,
            groundedAnswer.RetrievalLatencyMilliseconds,
            groundedAnswer.ModelLatencyMilliseconds,
            groundedAnswer.TotalLatencyMilliseconds,
            true);

        var result = new EvaluatePolicyQuestionResult(question, groundedAnswer, pendingReview, telemetry);
        await _resultRepository.SaveAsync(result, cancellationToken);

        await _eventPublisher.PublishEventAsync(
            new Messaging.RecommendationCreated(pendingReview.Id, request.CorrelationId, Guid.NewGuid().ToString("N")),
            request.CorrelationId,
            Guid.NewGuid().ToString("N"),
            cancellationToken);

        return result;
    }
}
