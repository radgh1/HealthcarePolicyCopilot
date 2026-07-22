using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Application.Interfaces;

public interface IAuditService
{
    Task RecordAsync(AuditEntry entry, CancellationToken cancellationToken);

    Task<IReadOnlyList<AuditEntry>> ListAsync(CancellationToken cancellationToken);
}
