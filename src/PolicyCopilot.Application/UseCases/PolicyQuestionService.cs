using System.Diagnostics;
using System.Text.RegularExpressions;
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

        var asOf = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);
        var applicableSearchResults = searchResults
            .Where(hit => IsApplicable(hit.Chunk, request.Jurisdiction, request.PlanType, asOf))
            .ToArray();
        var modelTimer = Stopwatch.StartNew();
        var response = await _model.GenerateGroundedResponseAsync(question.Question, applicableSearchResults, cancellationToken);
        modelTimer.Stop();
        var lookup = applicableSearchResults.ToDictionary(x => x.Chunk.Id, StringComparer.Ordinal);
        if (response.CitationChunkIds.Any(id => !lookup.ContainsKey(id)))
            throw new InvalidOperationException("The model returned a citation that was not present in the retrieval results.");
        var citedChunks = response.CitationChunkIds.Distinct(StringComparer.Ordinal).Select(id => lookup[id].Chunk).ToArray();
        var citedEvidence = citedChunks.Select(c =>
            new PolicyEvidence(c.PolicyDocumentId.ToString(), c.DocumentTitle, c.Content)).ToArray();
        var unresolved = PolicyEvidence.FindUnresolvedConflict(citedEvidence) is not null;
        var precedence = PolicyEvidence.FindPrecedence(citedEvidence) is not null;
        var reportedDisagreement = PolicyEvidence.ReportsDisagreement(question.Question) ||
            PolicyEvidence.ReportsDisagreement(response.Answer) ||
            citedChunks.Any(chunk => PolicyEvidence.ReportsDisagreement(chunk.Content));
        var unsubstantiatedDisagreement = reportedDisagreement && !unresolved && !precedence;
        var effectiveCitedChunks = unsubstantiatedDisagreement ? [] : citedChunks;
        var citations = effectiveCitedChunks.Select(c => new Citation(c.PolicyDocumentId, c.DocumentTitle, c.Section, c.PageNumber, c.Id, c.ChunkIndex, c.Content)).ToList();
        var sufficient = response.SufficientEvidence && citations.Count > 0 && !unsubstantiatedDisagreement;
        if (response.SufficientEvidence && citations.Count == 0 && !unsubstantiatedDisagreement)
            throw new InvalidOperationException("A sufficient-evidence answer must contain at least one valid citation.");
        var answerText = sufficient ? response.Answer : Refusal;
        var missing = sufficient ? response.MissingInformation : unsubstantiatedDisagreement
            ? ["The reported disagreement is not substantiated by both active applicable policies."]
            : response.MissingInformation.Count > 0 ? response.MissingInformation : ["Additional policy evidence is required."];
        var estimatedCost = _costs.EstimateCost(response.ModelName, response.InputTokens, response.OutputTokens);
        total.Stop();
        var answer = new GroundedAnswer(question.Id, answerText, citations, response.Confidence, sufficient, missing,
            response.ModelName, response.ModelVersion, response.PromptVersion, response.InputTokens, response.OutputTokens,
            estimatedCost, retrieval.ElapsedMilliseconds, modelTimer.ElapsedMilliseconds, total.ElapsedMilliseconds)
        {
            ProviderName = response.ProviderName,
            TokenUsageKind = response.TokenUsageKind
        };
        await AuditAsync(sufficient ? "GroundedAnswerCreated" : "InsufficientEvidenceReturned", "GroundedAnswer", question.Id,
            response.ProviderName, "System", $"Citations={citations.Count}; SufficientEvidence={sufficient}", correlationId, cancellationToken);

        AuthorizationRecommendation? review = null;
        if (unresolved || unsubstantiatedDisagreement ||
            DecisionTerms.Any(term => question.Question.Contains(term, StringComparison.OrdinalIgnoreCase)))
        {
            var draft = await _recommendations.DraftAsync(question, answer, cancellationToken);
            review = await _reviews.CreatePendingReviewAsync(draft with { ReviewStatus = ReviewStatus.Pending }, correlationId, cancellationToken);
            await AuditAsync("RecommendationCreated", "AuthorizationRecommendation", review.Id, response.ProviderName, "System",
                "Draft recommendation created; human review required.", correlationId, cancellationToken);
        }

        var telemetry = new UsageTelemetry(correlationId, Activity.Current?.TraceId.ToString() ?? correlationId,
            answer.ModelName, answer.ModelVersion, answer.PromptVersion, answer.InputTokens, answer.OutputTokens, answer.EstimatedCost,
            searchResults.Count, answer.RetrievalLatencyMilliseconds, answer.ModelLatencyMilliseconds, answer.TotalLatencyMilliseconds,
            review is not null, sufficient)
        {
            ProviderName = answer.ProviderName,
            TokenUsageKind = answer.TokenUsageKind
        };
        var result = new EvaluatePolicyQuestionResult(question, answer, review, telemetry);
        await _results.SaveAsync(result, cancellationToken);
        return result;
    }

    private Task AuditAsync(string action, string type, Guid id, string actor, string role, string details, string correlationId, CancellationToken ct) =>
        _audit.RecordAsync(new AuditEntry(Guid.NewGuid(), correlationId, action, type, id.ToString(), actor, role, _clock.UtcNow, details), ct);

    private static bool IsApplicable(PolicyChunk chunk, string? jurisdiction, string? planType, DateOnly asOf) =>
        (chunk.EffectiveDate is null || chunk.EffectiveDate <= asOf) &&
        (chunk.ExpirationDate is null || chunk.ExpirationDate >= asOf) &&
        (string.IsNullOrWhiteSpace(jurisdiction) ||
         string.Equals(chunk.Jurisdiction, jurisdiction, StringComparison.OrdinalIgnoreCase)) &&
        (string.IsNullOrWhiteSpace(planType) ||
         string.Equals(chunk.PlanType, planType, StringComparison.OrdinalIgnoreCase));
}

public sealed record PolicyEvidence(string DocumentId, string Title, string Text)
{
    private const RegexOptions Rules = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly Regex Permission = new(@"\b(?<subject>[\w-]+(?: +[\w-]+){0,7}) +(?:is (?:permitted|covered)|remains (?:permitted|covered)|may be (?:covered|authorized)|is allowed)\b(?<scope>[^.!?;]*)[.!?;]", Rules);
    private static readonly Regex Prohibition = new(@"\b(?<subject>[\w-]+(?: +[\w-]+){0,7}) +(?:is prohibited|must not be (?:covered|authorized)|is forbidden)\b(?<scope>[^.!?;]*)[.!?;]", Rules);
    private static readonly Regex Waiver = new(@"\b(?<criterion>[\w-]+)(?: status)? is not required\b[^.!?]*[.!?]", Rules);
    private static readonly Regex Necessary = new(@"\b(?:only (?:when|if)|unless)\b(?<condition>[^.!?;]+)[.!?;]", Rules);
    private static readonly Regex SameScopeReference = new(@"\bfor the same\s+(?<scope>[^.!?]*?)\s+\b(?:covered|governed)\s+by\b", Rules);
    private static readonly Regex Disagreement = new(
        @"\b(?:(?:these|both|the|two)\s+)?(?:polic(?:y|ies)|rules?|requirements?)\s+(?:conflict|are conflicting|contradict|disagree)\b|" +
        @"\b(?:conflict|contradiction|disagreement)\s+between\s+(?:the\s+)?(?:two\s+)?polic(?:y|ies)\b|" +
        @"\bpolic(?:y|ies)\s+[a-z0-9-]+(?:\s+and\s+(?:polic(?:y|ies)\s+)?[a-z0-9-]+)?\s+(?:conflict|conflicts|contradict|contradicts|disagree|disagrees)\b", Rules);
    private static readonly HashSet<string> ScopeGlue = new(StringComparer.Ordinal)
        { "a", "an", "and", "by", "for", "member", "members", "or", "same", "service", "services", "the" };

    public static (int First, int Second)? FindConflict(IReadOnlyList<PolicyEvidence> evidence) =>
        FindPair(evidence, (a, b) => !Overrides(a, b) && !Overrides(b, a) &&
            (OpposesDirect(a.Text, b.Text) || OpposesDirect(b.Text, a.Text)));

    public static (int First, int Second)? FindReferencedConflict(IReadOnlyList<PolicyEvidence> evidence) =>
        FindPair(evidence, (a, b) => !Overrides(a, b) && !Overrides(b, a) &&
            (HasReferencedScopeConflict(a, b) || HasReferencedScopeConflict(b, a)));

    public static (int First, int Second)? FindUnresolvedConflict(IReadOnlyList<PolicyEvidence> evidence) =>
        FindConflict(evidence) ?? FindReferencedConflict(evidence);

    public static (int First, int Second)? FindPrecedence(IReadOnlyList<PolicyEvidence> evidence) =>
        FindPair(evidence, (a, b) => Overrides(a, b) || Overrides(b, a));

    public static bool ReportsDisagreement(string text) => Disagreement.IsMatch(Normalize(text));

    private static (int, int)? FindPair(IReadOnlyList<PolicyEvidence> evidence, Func<PolicyEvidence, PolicyEvidence, bool> matches)
    {
        for (var first = 0; first < evidence.Count; first++)
            for (var second = first + 1; second < evidence.Count; second++)
                if (evidence[first].DocumentId != evidence[second].DocumentId && matches(evidence[first], evidence[second]))
                    return (first, second);
        return null;
    }

    private static bool OpposesDirect(string allowing, string restricting)
    {
        allowing = Normalize(allowing);
        restricting = Normalize(restricting);
        foreach (Match permission in Permission.Matches(allowing))
            foreach (Match prohibition in Prohibition.Matches(restricting))
            {
                var subject = Subject(permission);
                if (subject != Subject(prohibition))
                    continue;
                var restriction = prohibition.Groups["scope"].Value.Trim();
                var permissionScope = permission.Groups["scope"].Value.Trim();
                if (restriction.Length == 0 || permissionScope == restriction ||
                    (restriction.StartsWith("after ", StringComparison.Ordinal) &&
                     permissionScope.StartsWith(restriction + " when ", StringComparison.Ordinal)))
                    return true;
            }

        return false;
    }

    private static bool HasReferencedScopeConflict(PolicyEvidence allowing, PolicyEvidence restricting)
    {
        var text = Normalize(restricting.Text);
        var scopeReference = SameScopeReference.Match(text);
        if (!scopeReference.Success || !ReferencesPolicy(text, allowing.Title) ||
            !ScopeMatches(allowing.Text, scopeReference.Groups["scope"].Value))
            return false;

        var allowed = Normalize(allowing.Text);
        return Waiver.Matches(allowed).Any(waiver => Necessary.Matches(text).Any(required =>
            Regex.IsMatch(required.Groups["condition"].Value,
                @"\b(?:is|be|are) " + Regex.Escape(waiver.Groups["criterion"].Value) + @"\b", Rules)));
    }

    private static bool ScopeMatches(string evidenceText, string referencedScope)
    {
        var scopeTerms = Regex.Matches(referencedScope, @"[\p{L}\p{N}]+")
            .Select(match => match.Value)
            .Where(term => !ScopeGlue.Contains(term))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var evidence = Normalize(evidenceText);
        return scopeTerms.Length > 0 && scopeTerms.All(term =>
            Regex.IsMatch(evidence, @"\b" + Regex.Escape(term) + @"\b", Rules));
    }

    private static bool ReferencesPolicy(string text, string title)
    {
        var normalizedTitle = Normalize(title);
        if (text.Contains(normalizedTitle, StringComparison.Ordinal))
            return true;

        var marker = Regex.Match(normalizedTitle, @"\b(?<kind>policy|rule|standard|addendum) (?<name>[a-z0-9-]+)$", Rules);
        return marker.Success && Regex.IsMatch(text,
            @"\b" + Regex.Escape(marker.Groups["kind"].Value) + @"\s+" +
            Regex.Escape(marker.Groups["name"].Value) + @"\b", Rules);
    }

    private static string Subject(Match clause) =>
        string.Join(' ', clause.Groups["subject"].Value.Split(' ').TakeLast(2));

    private static bool Overrides(PolicyEvidence source, PolicyEvidence other)
    {
        var link = Regex.Match(Normalize(source.Text),
            @"\bfor (?<scope>[^,.!?;]+), this " + Regex.Escape(Normalize(source.Title)) +
            @" (?:expressly )?(?:supersedes(?: and controls over)?|overrides) (?:the )?" +
            Regex.Escape(Normalize(other.Title)) + @"(?=[\s,.!?;])", Rules);
        if (!link.Success)
            return false;

        var baseScope = Regex.Match(Normalize(other.Text), @"\bfor (?<scope>[^,.!?;]+),", Rules);
        if (!baseScope.Success)
            return false;

        var riderScope = link.Groups["scope"].Value.Trim();
        var baseScopeText = baseScope.Groups["scope"].Value.Trim();
        return string.Equals(baseScopeText, riderScope, StringComparison.Ordinal) ||
            baseScopeText.EndsWith(" " + riderScope, StringComparison.Ordinal);
    }

    private static string Normalize(string text) => Regex.Replace(text, @"\s+", " ").Trim().ToLowerInvariant();
}
