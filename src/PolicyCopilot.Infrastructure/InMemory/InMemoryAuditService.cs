using System.Collections.Concurrent;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Infrastructure.InMemory;

public sealed class InMemoryAuditService : IAuditService
{
    private readonly ConcurrentQueue<AuditEntry> _entries = new();

    public Task RecordAsync(AuditEntry entry, CancellationToken cancellationToken)
    {
        _entries.Enqueue(entry);
        return Task.CompletedTask;
    }

    public IReadOnlyList<AuditEntry> Entries => _entries.ToArray();

    public Task<IReadOnlyList<AuditEntry>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AuditEntry>>(_entries.ToArray());
}
