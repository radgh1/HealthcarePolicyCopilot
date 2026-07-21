using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Application.Interfaces;

public interface IPolicyDocumentRepository
{
    Task AddAsync(PolicyDocument document, CancellationToken cancellationToken);

    Task<IReadOnlyList<PolicyDocument>> ListAsync(CancellationToken cancellationToken);

    Task<PolicyDocument?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
}
