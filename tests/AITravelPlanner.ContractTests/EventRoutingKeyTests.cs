using AITravelPlanner.Infrastructure.EventBus;

namespace AITravelPlanner.ContractTests;

public sealed class EventRoutingKeyTests
{
    [Fact]
    public void FromTypeUsesLowercaseFullTypeNameAsRoutingKey()
    {
        var routingKey = EventRoutingKey.FromType(typeof(SampleEvent));

        Assert.Equal(
            "aitravelplanner.contracttests.eventroutingkeytests.sampleevent",
            routingKey);
    }

    private sealed class SampleEvent
    {
    }
}
