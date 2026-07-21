using System.Collections.Concurrent;
using PolicyCopilot.Application.Interfaces;

namespace PolicyCopilot.Infrastructure.InMemory;

public sealed class InMemoryMessagePublisher : IMessagePublisher
{
    private readonly ConcurrentDictionary<string, object> _messages = new(StringComparer.Ordinal);

    public Task PublishCommandAsync<TCommand>(
        TCommand command,
        string correlationId,
        string messageId,
        CancellationToken cancellationToken)
    {
        _messages.TryAdd(messageId, command!);
        return Task.CompletedTask;
    }
}
