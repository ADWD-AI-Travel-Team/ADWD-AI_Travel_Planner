using AITravelPlanner.Infrastructure.EventBus;
using eShop.EventBus.Events;

namespace AITravelPlanner.ContractTests;

public sealed class EventRoutingKeyTests
{
    [Fact]
    public void FromTypeUsesTypeNameAsRoutingKey()
    {
        var routingKey = EventRoutingKey.FromType(typeof(SampleEvent));

        Assert.Equal("SampleEvent", routingKey);
    }

    private sealed record SampleEvent : IntegrationEvent;
}
