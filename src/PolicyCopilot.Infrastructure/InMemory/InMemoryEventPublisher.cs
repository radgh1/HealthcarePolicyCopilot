using System.Collections.Concurrent;
using PolicyCopilot.Application.Interfaces;

namespace PolicyCopilot.Infrastructure.InMemory;

public sealed class InMemoryEventPublisher : IEventPublisher
{
    private readonly ConcurrentDictionary<string, object> _events = new(StringComparer.Ordinal);

    public Task PublishEventAsync<TEvent>(
        TEvent eventPayload,
        string correlationId,
        string eventId,
        CancellationToken cancellationToken)
    {
        _events.TryAdd(eventId, eventPayload!);
        return Task.CompletedTask;
    }
}
