using System.Collections.Concurrent;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Infrastructure.InMemory;

public sealed class InMemoryPolicyChunkRepository : IPolicyChunkRepository
{
    private readonly ConcurrentDictionary<string, PolicyChunk> _chunks = new(StringComparer.Ordinal);

    public Task AddRangeAsync(IReadOnlyList<PolicyChunk> chunks, CancellationToken cancellationToken)
    {
        foreach (var chunk in chunks)
        {
            _chunks[chunk.Id] = chunk;
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<PolicyChunk>> ListAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<PolicyChunk> result = _chunks.Values.OrderBy(x => x.ChunkIndex).ToList();
        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<PolicyChunk>> ListByDocumentIdAsync(Guid policyDocumentId, CancellationToken cancellationToken)
    {
        IReadOnlyList<PolicyChunk> result = _chunks.Values
            .Where(x => x.PolicyDocumentId == policyDocumentId)
            .OrderBy(x => x.ChunkIndex)
            .ToList();

        return Task.FromResult(result);
    }
}
