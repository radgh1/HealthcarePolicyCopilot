namespace PolicyCopilot.Application.Interfaces;

public interface IMessagePublisher
{
    Task PublishCommandAsync<TCommand>(
        TCommand command,
        string correlationId,
        string messageId,
        CancellationToken cancellationToken);
}
