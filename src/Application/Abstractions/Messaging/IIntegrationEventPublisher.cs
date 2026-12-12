using eShop.EventBus.Events;

namespace eShop.EventBus.Abstractions;

public interface IIntegrationEventPublisher
{
    Task PublishAsync(
        IntegrationEvent integrationEvent,
        CancellationToken cancellationToken = default);
}
