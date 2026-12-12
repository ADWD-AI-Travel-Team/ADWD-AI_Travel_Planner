using eShop.EventBus.Events;
using MediatR;

namespace eShop.EventBus.Abstractions;

public interface IIntegrationEventHandler<in TIntegrationEvent> :
    IIntegrationEventHandler,
    INotificationHandler<TIntegrationEvent>
    where TIntegrationEvent : IntegrationEvent
{
    Task Handle(TIntegrationEvent @event);

    Task IIntegrationEventHandler.Handle(IntegrationEvent @event) => Handle((TIntegrationEvent)@event);

    Task INotificationHandler<TIntegrationEvent>.Handle(
        TIntegrationEvent @event,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Handle(@event);
    }
}

public interface IIntegrationEventHandler
{
    Task Handle(IntegrationEvent @event);
}
