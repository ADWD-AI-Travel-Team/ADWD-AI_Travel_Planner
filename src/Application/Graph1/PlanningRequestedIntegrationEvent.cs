using eShop.EventBus.Abstractions;
using eShop.EventBus.Events;
using MediatR;

namespace AITravelPlanner.Application.Graph1;

public sealed record PlanningRequestedIntegrationEvent(Guid RunId, Guid CorrelationId) : IntegrationEvent
{
    public int SchemaVersion { get; init; } = 1;
}

public sealed class PublishPlanningRequestedHandler(IIntegrationEventPublisher publisher)
    : INotificationHandler<PlanningRequestedIntegrationEvent>
{
    public Task Handle(PlanningRequestedIntegrationEvent notification, CancellationToken cancellationToken)
        => publisher.PublishAsync(notification, cancellationToken);
}
