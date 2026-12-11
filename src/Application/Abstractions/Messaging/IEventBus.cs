namespace Application.Abstractions.Messaging;

public interface IEventBus
{
    Task PublishAsync(
        string routingKey,
        string messageId,
        string payload,
        CancellationToken cancellationToken = default);
}
