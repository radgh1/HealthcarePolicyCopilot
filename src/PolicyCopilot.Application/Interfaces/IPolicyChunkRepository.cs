using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Application.Interfaces;

public interface IPolicyChunkRepository
{
    Task AddRangeAsync(IReadOnlyList<PolicyChunk> chunks, CancellationToken cancellationToken);

    Task<IReadOnlyList<PolicyChunk>> ListAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<PolicyChunk>> ListByDocumentIdAsync(Guid policyDocumentId, CancellationToken cancellationToken);
}
