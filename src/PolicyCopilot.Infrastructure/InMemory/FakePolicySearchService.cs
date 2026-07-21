using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Infrastructure.InMemory;

public sealed class FakePolicySearchService : IPolicySearchService
{
    private readonly IPolicyChunkRepository _chunkRepository;
    private readonly IClock _clock;

    public FakePolicySearchService(IPolicyChunkRepository chunkRepository, IClock clock)
    {
        _chunkRepository = chunkRepository;
        _clock = clock;
    }

    public async Task<IReadOnlyList<PolicyChunk>> SearchAsync(PolicySearchRequest request, CancellationToken cancellationToken)
    {
        var allChunks = await _chunkRepository.ListAsync(cancellationToken);
        var today = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);

        var filtered = allChunks.Where(chunk =>
            (chunk.EffectiveDate is null || chunk.EffectiveDate <= today) &&
            (chunk.ExpirationDate is null || chunk.ExpirationDate >= today) &&
            (string.IsNullOrWhiteSpace(request.Jurisdiction) ||
             string.Equals(chunk.Jurisdiction, request.Jurisdiction, StringComparison.OrdinalIgnoreCase)) &&
            (string.IsNullOrWhiteSpace(request.PlanType) ||
             string.Equals(chunk.PlanType, request.PlanType, StringComparison.OrdinalIgnoreCase)));

        var terms = request.Question
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => x.ToLowerInvariant())
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        return filtered
            .Select(chunk => new
            {
                Chunk = chunk,
                Score = terms.Count(term => chunk.Content.Contains(term, StringComparison.OrdinalIgnoreCase))
            })
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Chunk.ChunkIndex)
            .Take(request.Top)
            .Select(x => x.Chunk)
            .ToList();
    }
}
