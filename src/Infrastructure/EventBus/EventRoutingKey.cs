using System.Text;

namespace AITravelPlanner.Infrastructure.EventBus;

public static class EventRoutingKey
{
    public static string FromType(Type eventType)
    {
        ArgumentNullException.ThrowIfNull(eventType);

        var routingKey = (eventType.FullName ?? eventType.Name)
            .Replace('+', '.')
            .ToLowerInvariant();

        if (routingKey.Length == 0 || Encoding.UTF8.GetByteCount(routingKey) > 255)
        {
            throw new ArgumentException(
                "The event type cannot be represented as a RabbitMQ routing key.",
                nameof(eventType));
        }

        return routingKey;
    }
}
