using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;

namespace PolicyCopilot.Infrastructure.InMemory;

public sealed class DeterministicGroundedLanguageModelService : ILanguageModelService
{
    public const string Refusal = "The indexed policy documents do not contain sufficient evidence to answer this question.";
    private readonly LocalRagOptions _options;
    public DeterministicGroundedLanguageModelService(IOptions<LocalRagOptions> options) => _options = options.Value;

    public Task<GroundedModelResponse> GenerateGroundedResponseAsync(string question, IReadOnlyList<PolicySearchResult> results, CancellationToken cancellationToken)
    {
        var usable = results.Where(x => x.Score >= _options.MinimumRelevanceScore).Take(2).ToArray();
        var inputTokens = EstimateTokens(question) + results.Sum(x => EstimateTokens(x.Chunk.Content));
        if (usable.Length == 0)
            return Task.FromResult(Response(Refusal, false, "Low", ["Relevant policy evidence was not found."], [], inputTokens));

        var sentences = usable.Select(x => FirstSentence(x.Chunk.Content)).Where(x => x.Length > 0).Distinct().ToArray();
        var answer = string.Join(' ', sentences);
        var missing = question.Contains("documentation", StringComparison.OrdinalIgnoreCase) &&
            !usable.Any(x => x.Chunk.Content.Contains("documentation", StringComparison.OrdinalIgnoreCase))
            ? new[] { "Required documentation is not stated in the retrieved evidence." } : [];
        return Task.FromResult(Response(answer, true, usable[0].Score >= 8 ? "High" : "Medium", missing,
            usable.Select(x => x.Chunk.Id).ToArray(), inputTokens));
    }

    private static GroundedModelResponse Response(string answer, bool sufficient, string confidence, IReadOnlyList<string> missing,
        IReadOnlyList<string> ids, int inputTokens) => new(answer, sufficient, confidence, missing, ids,
            "local-deterministic-rag", "1.0", "grounded-answer-v1", inputTokens, EstimateTokens(answer));
    private static int EstimateTokens(string value) => Math.Max(1, (int)Math.Ceiling(value.Length / 4d));
    private static string FirstSentence(string content)
    {
        var normalized = Regex.Replace(content, "\\s+", " ").Trim();
        var end = normalized.IndexOfAny(['.', '!', '?']);
        return end >= 0 ? normalized[..(end + 1)] : normalized;
    }
}
