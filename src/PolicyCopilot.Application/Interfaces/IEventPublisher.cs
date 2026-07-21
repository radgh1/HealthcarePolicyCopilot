namespace PolicyCopilot.Application.Interfaces;

public interface IEventPublisher
{
    Task PublishEventAsync<TEvent>(
        TEvent eventPayload,
        string correlationId,
        string eventId,
        CancellationToken cancellationToken);
}
