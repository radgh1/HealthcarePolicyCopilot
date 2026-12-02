using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Application.UseCases;

namespace PolicyCopilot.Infrastructure.InMemory;

public sealed class DeterministicGroundedLanguageModelService : ILanguageModelService
{
    public const string Refusal = "The indexed policy documents do not contain sufficient evidence to answer this question.";
    private readonly LocalRagOptions _options;
    public DeterministicGroundedLanguageModelService(IOptions<LocalRagOptions> options) => _options = options.Value;

    public Task<GroundedModelResponse> GenerateGroundedResponseAsync(string question, IReadOnlyList<PolicySearchResult> results, CancellationToken cancellationToken)
    {
        var relevant = results.Where(x => x.Score >= _options.MinimumRelevanceScore).ToArray();
        var usable = relevant.Take(2).ToArray();
        var inputTokens = EstimateTokens(question) + results.Sum(x => EstimateTokens(x.Chunk.Content));
        var passages = relevant.Select(hit => new PolicyEvidence(hit.Chunk.PolicyDocumentId.ToString(),
            hit.Chunk.DocumentTitle, Excerpt(hit))).ToArray();
        var conflictEvidence = results.Select(hit => new PolicyEvidence(hit.Chunk.PolicyDocumentId.ToString(),
            hit.Chunk.DocumentTitle, Excerpt(hit))).ToArray();
        var conflict = PolicyEvidence.FindUnresolvedConflict(passages);
        IReadOnlyList<PolicyEvidence> conflictPassages = passages;
        IReadOnlyList<PolicySearchResult> conflictHits = relevant;
        if (conflict is null)
        {
            conflict = PolicyEvidence.FindReferencedConflict(conflictEvidence);
            conflictPassages = conflictEvidence;
            conflictHits = results;
        }
        if (conflict is { } pair)
        {
            var first = conflictPassages[pair.First];
            var second = conflictPassages[pair.Second];
            var explanation = $"{first.Title} states: {first.Text} {second.Title} states: {second.Text} " +
                "These policies conflict. Precedence is not established. This conflict must be escalated for human review; " +
                "the recommendation remains pending. No approval or denial is issued.";
            return Task.FromResult(Response(explanation, true, "Medium", [],
                [conflictHits[pair.First].Chunk.Id, conflictHits[pair.Second].Chunk.Id], inputTokens));
        }

        var precedence = PolicyEvidence.FindPrecedence(passages);
        if (precedence is { } linked)
            usable = [relevant[linked.First], relevant[linked.Second]];
        else if (PolicyEvidence.ReportsDisagreement(question) ||
            passages.Any(passage => PolicyEvidence.ReportsDisagreement(passage.Text)))
            return Task.FromResult(Response(Refusal, false, "Low",
                ["The retrieved evidence does not substantiate both sides of the reported disagreement."], [], inputTokens));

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

    private static GroundedModelResponse Response(string answer, bool sufficient, string confidence, IReadOnlyList<string> missing,
        IReadOnlyList<string> ids, int inputTokens) => new(answer, sufficient, confidence, missing, ids,
            "local-deterministic-rag", "1.0", "grounded-answer-v1", inputTokens, EstimateTokens(answer));
    private static int EstimateTokens(string value) => Math.Max(1, (int)Math.Ceiling(value.Length / 4d));
}
