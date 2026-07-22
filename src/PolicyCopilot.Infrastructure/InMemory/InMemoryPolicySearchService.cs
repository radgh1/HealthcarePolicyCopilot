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
        var terms = Words().Matches(request.Question.ToLowerInvariant()).Select(x => x.Value)
            .Where(x => x.Length > 2 && !StopWords.Contains(x)).Distinct(StringComparer.Ordinal).ToArray();
        var phrase = string.Join(' ', terms);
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
                var matched = terms.Where(t => content.Contains(t, StringComparison.Ordinal)).ToArray();
                var frequency = matched.Sum(t => Regex.Matches(content, $"\\b{Regex.Escape(t)}\\b", RegexOptions.IgnoreCase).Count);
                var score = frequency + matched.Length * 1.5 + matched.Count(t => title.Contains(t, StringComparison.Ordinal)) * 2.0 +
                    matched.Count(t => section.Contains(t, StringComparison.Ordinal)) * 1.5 +
                    (phrase.Length > 0 && content.Contains(phrase, StringComparison.Ordinal) ? 4.0 : 0.0);
                return new PolicySearchResult(c, score, matched);
            })
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score).ThenBy(x => x.Chunk.PolicyDocumentId).ThenBy(x => x.Chunk.ChunkIndex)
            .Take(request.Top <= 0 ? 5 : request.Top).ToList();
    }

    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal) { "the", "and", "does", "this", "that", "before", "with", "from", "what", "when", "where", "which", "policy", "require", "required" };
    [GeneratedRegex("[a-z0-9]+", RegexOptions.Compiled)] private static partial Regex Words();
}
