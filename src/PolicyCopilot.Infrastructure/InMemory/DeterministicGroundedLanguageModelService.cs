using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Application.UseCases;
using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Infrastructure.InMemory;

public sealed class DeterministicGroundedLanguageModelService : ILanguageModelService
{
    public const string Refusal = "The indexed policy documents do not contain sufficient evidence to answer this question.";
    private readonly LocalRagOptions _options;
    private readonly IClock _clock;
    public DeterministicGroundedLanguageModelService(IOptions<LocalRagOptions> options, IClock? clock = null)
    {
        _options = options.Value;
        _clock = clock ?? new SystemClock();
    }

    public Task<GroundedModelResponse> GenerateGroundedResponseAsync(string question, IReadOnlyList<PolicySearchResult> results, CancellationToken cancellationToken)
    {
        var asOf = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);
        var applicableResults = results.Where(hit => IsActive(hit.Chunk, asOf)).ToArray();
        var relevant = applicableResults.Where(x => x.Score >= _options.MinimumRelevanceScore).ToArray();
        var usable = relevant.Take(2).ToArray();
        var inputTokens = EstimateTokens(question) + results.Sum(x => EstimateTokens(x.Chunk.Content));
        var passages = relevant.Select(hit => new PolicyEvidence(hit.Chunk.PolicyDocumentId.ToString(),
            hit.Chunk.DocumentTitle, Excerpt(hit))).ToArray();
        var relationships = PolicyEvidenceRelationshipResolver.FindRelationships(question, applicableResults, asOf);
        var unresolvedConflict = relationships.FirstOrDefault(
            relationship => relationship.Type == PolicyEvidenceRelationshipType.Contradicts);
        if (unresolvedConflict is not null)
        {
            var source = applicableResults.Single(hit => hit.Chunk.Id == unresolvedConflict.SourceEvidenceId);
            var target = applicableResults.Single(hit => hit.Chunk.Id == unresolvedConflict.TargetEvidenceId);
            return Task.FromResult(ConflictResponse(
                unresolvedConflict.SourceSupportingText, unresolvedConflict.TargetSupportingText, source, target, inputTokens));
        }

        if (!PolicyEvidenceRelationshipResolver.HasSpecificQuestionAnchors(question) &&
            relevant.Select(hit => hit.Chunk.PolicyDocumentId).Distinct().Count() == 2)
        {
            var conflictCandidates = relevant;
            var conflictEvidence = conflictCandidates.Select(hit => new PolicyEvidence(hit.Chunk.PolicyDocumentId.ToString(),
                hit.Chunk.DocumentTitle, Excerpt(hit))).ToArray();
            if (PolicyEvidence.FindUnresolvedConflict(conflictEvidence) is { } pair)
            {
                var first = conflictCandidates[pair.First];
                var second = conflictCandidates[pair.Second];
                if (string.Equals(first.Chunk.Jurisdiction, second.Chunk.Jurisdiction, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(first.Chunk.PlanType, second.Chunk.PlanType, StringComparison.OrdinalIgnoreCase))
                    return Task.FromResult(ConflictResponse(conflictEvidence[pair.First].Text,
                        conflictEvidence[pair.Second].Text, first, second, inputTokens));
            }
        }

        var relationshipSelection = PolicyEvidenceRelationshipResolver.SelectForQuestion(
            question, applicableResults, asOf, relationships);
        if (relationshipSelection is not null)
            return Task.FromResult(Response(relationshipSelection.Answer, relationshipSelection.SufficientEvidence,
                relationshipSelection.SufficientEvidence ? "Medium" : "Low",
                relationshipSelection.MissingInformation,
                relationshipSelection.SelectedEvidence.Select(hit => hit.Chunk.Id).ToArray(), inputTokens));

        var precedence = PolicyEvidence.FindPrecedence(passages);
        if (precedence is { } linked)
            usable = [relevant[linked.First], relevant[linked.Second]];
        else if (PolicyEvidence.ReportsDisagreement(question) ||
            passages.Any(passage => PolicyEvidence.ReportsDisagreement(passage.Text)))
            return Task.FromResult(Response(Refusal, false, "Low",
                ["The retrieved evidence does not substantiate both sides of the reported disagreement."], [], inputTokens));
        else if (PolicyEvidenceRelationshipResolver.RequestsMultiplePolicyAspects(question))
            return Task.FromResult(Response(Refusal, false, "Low",
                ["A supported relationship between the requested active policies was not established."], [], inputTokens));

        var seenExcerpts = new HashSet<string>(StringComparer.Ordinal);
        var seenCitationIds = new HashSet<string>(StringComparer.Ordinal);
        var excerpts = new List<string>();
        var citationIds = new List<string>();

        foreach (var hit in usable)
        {
            var excerpt = Excerpt(hit);
            if (excerpt.Length == 0 || !seenExcerpts.Add(excerpt))
                continue;

            excerpts.Add(excerpt);
            if (seenCitationIds.Add(hit.Chunk.Id))
                citationIds.Add(hit.Chunk.Id);
        }

        if (excerpts.Count == 0)
            return Task.FromResult(Response(Refusal, false, "Low", ["Relevant policy evidence was not found."], [], inputTokens));

        var answer = string.Join(' ', excerpts);
        var missing = question.Contains("documentation", StringComparison.OrdinalIgnoreCase) &&
            !usable.Any(x => x.Chunk.Content.Contains("documentation", StringComparison.OrdinalIgnoreCase))
            ? new[] { "Required documentation is not stated in the retrieved evidence." } : [];
        return Task.FromResult(Response(answer, true, usable[0].Score >= 8 ? "High" : "Medium", missing,
            citationIds.ToArray(), inputTokens));
    }

    private static string Excerpt(PolicySearchResult hit)
    {
        var lines = hit.Chunk.Content.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var text = string.Join(' ', lines.Where(line =>
            !string.Equals(line, hit.Chunk.DocumentTitle, StringComparison.OrdinalIgnoreCase) &&
            !Regex.IsMatch(line, @"^(?:Effective Date|Expiration Date|Jurisdiction|Plan Type):", RegexOptions.IgnoreCase)));
        var excerpt = Regex.Replace(text, @"\s+", " ").Trim();
        var complete = Regex.Match(excerpt, @"(?:^|[.!?]\s+)(?<sentence>\p{Lu}[^.!?]*[.!?])");
        if (complete.Success && complete.Index > 0)
            excerpt = excerpt[complete.Groups["sentence"].Index..];
        return excerpt;
    }

    private static bool IsActive(PolicyChunk chunk, DateOnly asOf) =>
        (chunk.EffectiveDate is null || chunk.EffectiveDate <= asOf) &&
        (chunk.ExpirationDate is null || chunk.ExpirationDate >= asOf);

    private static GroundedModelResponse ConflictResponse(string firstText, string secondText,
        PolicySearchResult first, PolicySearchResult second, int inputTokens)
    {
        var explanation = $"{first.Chunk.DocumentTitle} states: {firstText} " +
            $"{second.Chunk.DocumentTitle} states: {secondText} " +
            "These policies conflict. Precedence is not established. This conflict must be escalated for human review; " +
            "the recommendation remains pending. No approval or denial is issued.";
        return Response(explanation, true, "Medium", [], [first.Chunk.Id, second.Chunk.Id], inputTokens);
    }

    private static GroundedModelResponse Response(string answer, bool sufficient, string confidence, IReadOnlyList<string> missing,
        IReadOnlyList<string> ids, int inputTokens) => new(answer, sufficient, confidence, missing, ids,
            "local-deterministic-rag", "1.0", "grounded-answer-v1", inputTokens, EstimateTokens(answer))
        { ProviderName = "Deterministic" };
    private static int EstimateTokens(string value) => Math.Max(1, (int)Math.Ceiling(value.Length / 4d));
}
