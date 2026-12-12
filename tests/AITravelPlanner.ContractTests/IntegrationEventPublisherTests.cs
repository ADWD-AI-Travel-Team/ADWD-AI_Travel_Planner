using System.Text.Json;
using AITravelPlanner.Infrastructure.EventBus;
using Application.Abstractions.Messaging;
using eShop.EventBus.Abstractions;
using eShop.EventBus.Events;

namespace AITravelPlanner.ContractTests;

public sealed class IntegrationEventPublisherTests
{
    [Fact]
    public async Task Publishes_runtime_event_type_key_id_and_payload_to_event_bus()
    {
        var eventBus = new CapturingEventBus();
        var publisher = new IntegrationEventPublisher(eventBus);
        var integrationEvent = new SampleIntegrationEvent
        {
            Id = Guid.Parse("11111111-1111-1111-1111-111111111111"),
            PlaceName = "Kyoto"
        };

        await publisher.PublishAsync(integrationEvent);

        Assert.Equal(nameof(SampleIntegrationEvent), eventBus.RoutingKey);
        Assert.Equal(integrationEvent.Id.ToString(), eventBus.MessageId);
        using var payload = JsonDocument.Parse(eventBus.Payload!);
        Assert.Equal(
            integrationEvent.Id,
            payload.RootElement.GetProperty("id").GetGuid());
        Assert.Equal(
            integrationEvent.PlaceName,
            payload.RootElement.GetProperty("placeName").GetString());
    }

    private sealed record SampleIntegrationEvent : IntegrationEvent
    {
        public string PlaceName { get; init; } = string.Empty;
    }

    private sealed class CapturingEventBus : IEventBus
    {
        public string? RoutingKey { get; private set; }

        public string? MessageId { get; private set; }

        public string? Payload { get; private set; }

        public Task PublishAsync(
            string routingKey,
            string messageId,
            string payload,
            CancellationToken cancellationToken = default)
        {
            RoutingKey = routingKey;
            MessageId = messageId;
            Payload = payload;
            return Task.CompletedTask;
        }
    }
}
