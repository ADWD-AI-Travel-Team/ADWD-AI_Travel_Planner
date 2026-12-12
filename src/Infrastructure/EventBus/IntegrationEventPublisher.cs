using System.Text.Json;
using Application.Abstractions.Messaging;
using eShop.EventBus.Abstractions;
using eShop.EventBus.Events;

namespace AITravelPlanner.Infrastructure.EventBus;

public sealed class IntegrationEventPublisher(IEventBus eventBus) : IIntegrationEventPublisher
{
    private static readonly JsonSerializerOptions SerializerOptions =
        new(JsonSerializerDefaults.Web);

    public Task PublishAsync(
        IntegrationEvent integrationEvent,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var eventType = integrationEvent.GetType();
        return eventBus.PublishAsync(
            EventRoutingKey.FromType(eventType),
            integrationEvent.Id.ToString(),
            JsonSerializer.Serialize(integrationEvent, eventType, SerializerOptions),
            cancellationToken);
    }
}
