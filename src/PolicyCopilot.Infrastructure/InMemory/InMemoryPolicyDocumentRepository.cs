using System.Collections.Concurrent;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Infrastructure.InMemory;

public sealed class InMemoryPolicyDocumentRepository : IPolicyDocumentRepository
{
    private readonly ConcurrentDictionary<Guid, PolicyDocument> _documents = new();

    public Task AddAsync(PolicyDocument document, CancellationToken cancellationToken)
    {
        _documents[document.Id] = document;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<PolicyDocument>> ListAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<PolicyDocument> result = _documents.Values.OrderBy(x => x.UploadedAt).ToList();
        return Task.FromResult(result);
    }

    public Task<PolicyDocument?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        _documents.TryGetValue(id, out var document);
        return Task.FromResult(document);
    }
}
