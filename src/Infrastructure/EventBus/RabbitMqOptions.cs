namespace AITravelPlanner.Infrastructure.EventBus;

public sealed class RabbitMqOptions
{
    public string HostName { get; set; } = "localhost";

    public int Port { get; set; } = 5672;

    public string UserName { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    public string VirtualHost { get; set; } = "/";

    public string ExchangeName { get; set; } = "ai-travel-events";

    public string QueueName { get; set; } = "ai-travel-planner.integration-events";
}
