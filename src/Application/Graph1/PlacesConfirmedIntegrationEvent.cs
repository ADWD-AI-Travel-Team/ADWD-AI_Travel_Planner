using eShop.EventBus.Abstractions;
using eShop.EventBus.Events;
using MediatR;

namespace AITravelPlanner.Application.Graph1;

public sealed record PlacesConfirmedIntegrationEvent(Guid RunId) : IntegrationEvent
{
    public int SchemaVersion { get; init; } = 1;
}

public sealed class HandoffPlacesConfirmedHandler(
    IPlacesConfirmedHandoff handoff,
    IIntegrationEventPublisher publisher)
    : INotificationHandler<PlacesConfirmedIntegrationEvent>
{
    public async Task Handle(
        PlacesConfirmedIntegrationEvent notification,
        CancellationToken cancellationToken)
    {
        await handoff.HandoffAsync(notification.RunId, cancellationToken);
        await publisher.PublishAsync(notification, cancellationToken);
    }
}
