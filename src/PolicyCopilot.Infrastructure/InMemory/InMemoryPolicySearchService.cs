using System.Text.RegularExpressions;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;

namespace PolicyCopilot.Infrastructure.InMemory;

public sealed partial class InMemoryPolicySearchService : IPolicySearchService
{
    private readonly IPolicyChunkRepository _chunks;
    private readonly IClock _clock;
    public InMemoryPolicySearchService(IPolicyChunkRepository chunks, IClock clock) { _chunks = chunks; _clock = clock; }

    public async Task<IReadOnlyList<PolicySearchResult>> SearchAsync(PolicySearchRequest request, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);
        var question = request.Question.ToLowerInvariant();
        var terms = Words().Matches(question).Select(x => x.Value)
            .Where(x => x.Length > 2 && !StopWords.Contains(x)).Distinct(StringComparer.Ordinal).ToArray();
        var concepts = terms.Where(t => !QuestionScaffolding.Contains(t))
            .Select(NormalizeConcept).ToHashSet(StringComparer.Ordinal);
        if (concepts.Count == 0)
            return [];

        var phrase = string.Join(' ', terms);
        var asksAboutDecisionAuthority = DecisionIntent().IsMatch(question);
        var decisionConcepts = concepts.Where(DecisionConcepts.Contains).ToArray();
        var workflowSubjects = concepts.Where(t => !DecisionConcepts.Contains(t) && !WorkflowScaffolding.Contains(t))
            .ToArray();
        var requiredMatches = concepts.Count == 1 ? 1 : Math.Max(2, (concepts.Count + 1) / 2);
        var chunks = await _chunks.ListAsync(cancellationToken);

        return chunks.Where(c => (c.EffectiveDate is null || c.EffectiveDate <= today) &&
                (c.ExpirationDate is null || c.ExpirationDate >= today) &&
                (string.IsNullOrWhiteSpace(request.Jurisdiction) || string.Equals(c.Jurisdiction, request.Jurisdiction, StringComparison.OrdinalIgnoreCase)) &&
                (string.IsNullOrWhiteSpace(request.PlanType) || string.Equals(c.PlanType, request.PlanType, StringComparison.OrdinalIgnoreCase)))
            .Select(c =>
            {
                var content = c.Content.ToLowerInvariant();
                var title = c.DocumentTitle.ToLowerInvariant();
                var section = c.Section.ToLowerInvariant();
                var bodyConcepts = TokenConcepts(content);
                var matched = terms.Where(t => content.Contains(t, StringComparison.Ordinal) ||
                    bodyConcepts.Contains(NormalizeConcept(t))).ToArray();
                var frequency = matched.Sum(t => Regex.Matches(content, $"\\b{Regex.Escape(t)}\\b", RegexOptions.CultureInvariant).Count);
                var lexicalScore = frequency + matched.Length * 1.5 + matched.Count(t => title.Contains(t, StringComparison.Ordinal)) * 2.0 +
                    matched.Count(t => section.Contains(t, StringComparison.Ordinal)) * 1.5 +
                    (phrase.Length > 0 && content.Contains(phrase, StringComparison.Ordinal) ? 4.0 : 0.0);

                // Weak matches remain visible to search callers below the model's evidence threshold.
                var eligible = lexicalScore > 0 && PassageBoundary().Split(content).Any(passage =>
                {
                    var passageConcepts = TokenConcepts(passage);
                    var matches = concepts.Count(passageConcepts.Contains);
                    if (WorkflowRule().IsMatch(passage))
                    {
                        var appliesToSubject = workflowSubjects.Length > 0 &&
                            workflowSubjects.Count(passageConcepts.Contains) >= (workflowSubjects.Length + 1) / 2;
                        var explainsDecisionAuthority = asksAboutDecisionAuthority &&
                            decisionConcepts.Any(passageConcepts.Contains) && GeneralWorkflowScope().IsMatch(passage);
                        return (appliesToSubject && (matches >= requiredMatches ||
                            (asksAboutDecisionAuthority && decisionConcepts.Any(passageConcepts.Contains)))) ||
                            explainsDecisionAuthority;
                    }

                    return matches >= requiredMatches && RuleLanguage().IsMatch(passage);
                });
                var score = eligible ? 2.0 + lexicalScore : lexicalScore / (1.0 + lexicalScore);
                return new PolicySearchResult(c, score, matched);
            })
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score).ThenBy(x => x.Chunk.PolicyDocumentId).ThenBy(x => x.Chunk.ChunkIndex)
            .Take(request.Top <= 0 ? 5 : request.Top).ToList();
    }

    private static HashSet<string> TokenConcepts(string text) => Words().Matches(text)
        .Select(match => NormalizeConcept(match.Value)).ToHashSet(StringComparer.Ordinal);

    private static string NormalizeConcept(string word) => word switch
    {
        "auth" or "authorize" or "authorized" or "authorizes" or "authorizing" or "authorizations" => "authorization",
        "approve" or "approved" or "approves" or "approving" or "approvals" => "approval",
        "deny" or "denied" or "denies" or "denying" or "denials" => "denial",
        "decisions" or "decide" or "decides" or "decided" => "decision",
        "recommendations" => "recommendation",
        "remains" or "remaining" => "remain",
        "claims" => "claim",
        "waivers" => "waiver",
        _ => word
    };

    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal) { "the", "and", "does", "this", "that", "before", "with", "from", "what", "when", "where", "which", "policy", "require", "required" };
    private static readonly HashSet<string> QuestionScaffolding = new(StringComparer.Ordinal)
    {
        "are", "can", "could", "would", "should", "how", "who", "why", "for", "any", "about", "still", "since",
        "always", "please", "tell", "there", "some", "have", "has", "was", "were", "will", "been", "being"
    };
    private static readonly HashSet<string> DecisionConcepts = new(StringComparer.Ordinal)
    {
        "authorization", "approval", "denial", "decision", "recommendation"
    };
    private static readonly HashSet<string> WorkflowScaffolding = new(StringComparer.Ordinal)
    {
        "prior", "optional", "auto", "automatic", "automatically", "automated", "automation",
        "whose", "without", "bypass", "bypassing", "human", "review", "reviewer", "administrator"
    };

    [GeneratedRegex("[a-z0-9]+", RegexOptions.Compiled)] private static partial Regex Words();
    [GeneratedRegex(@"[.!?;]+\s+|\r?\n\s*\r?\n")] private static partial Regex PassageBoundary();
    [GeneratedRegex(@"\b(?:(?:must|shall|may)\s+(?:not\s+)?(?:be\s+(?:authorized|approved|denied|covered|excluded|reimbursed|submitted|received|provided|completed|required)|include|submit|provide|meet|obtain|receive|request|authorize|approve|deny|cover|reimburse|apply|qualify|remain|use)|requires?|only\s+(?:if|when)|subject\s+to|(?:is|are|remains?)\s+(?:not\s+)?(?:eligible|covered|excluded|prohibited|permitted|required|valid))\b")]
    private static partial Regex RuleLanguage();
    [GeneratedRegex(@"\b(?:auto|automatic|automatically|automated|automation|who|whose)\b|\b(?:without|bypass(?:ing)?)\s+(?:a\s+)?(?:human\s+)?(?:review|approval)\b")]
    private static partial Regex DecisionIntent();
    [GeneratedRegex(@"\brecommendations?\s+(?:(?:is|are|remain|remains)\s+)(?:only\s+)?(?:drafts?|provisional|preliminary|nonbinding)\b|\b(?:requires?|needs?|subject\s+to)\s+(?:\w+\s+){0,5}(?:human\s+review|review\s+by\s+(?:an?\s+)?(?:\w+\s+){0,3}(?:reviewer|administrator))\b|\b(?:human|reviewer|administrator)\b[^.!?;]{0,65}\b(?:must|shall|may|can)\s+(?:review|make|record|issue|decide|approve|deny)\b")]
    private static partial Regex WorkflowRule();
    [GeneratedRegex(@"^[ \t]*(?:all|every|each)\s+(?:(?:authorization|approval|denial)\s+)?(?:recommendations?|decisions?|determinations?|approvals?|denials?)\s+(?:is|are|remain|remains|requires?|needs?|must|shall)\b", RegexOptions.Multiline)]
    private static partial Regex GeneralWorkflowScope();
}
