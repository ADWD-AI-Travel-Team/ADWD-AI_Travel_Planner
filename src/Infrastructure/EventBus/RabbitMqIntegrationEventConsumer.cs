using System.Text.Json;
using AITravelPlanner.Application.Graph1;
using eShop.EventBus.Events;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace AITravelPlanner.Infrastructure.EventBus;

public sealed class RabbitMqIntegrationEventConsumer : BackgroundService
{
    private static readonly JsonSerializerOptions SerializerOptions =
        new(JsonSerializerDefaults.Web);

    private readonly RabbitMqOptions _options;
    private readonly ConnectionFactory _connectionFactory;
    private readonly Dictionary<string, Type> _eventTypesByRoutingKey;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly ILogger<RabbitMqIntegrationEventConsumer> _logger;

    public RabbitMqIntegrationEventConsumer(
        IOptions<RabbitMqOptions> options,
        IServiceScopeFactory serviceScopeFactory,
        ILogger<RabbitMqIntegrationEventConsumer> logger)
    {
        _options = options.Value;
        _serviceScopeFactory = serviceScopeFactory;
        _logger = logger;
        _connectionFactory = new ConnectionFactory
        {
            HostName = _options.HostName,
            Port = _options.Port,
            UserName = _options.UserName,
            Password = _options.Password,
            VirtualHost = _options.VirtualHost,
            AutomaticRecoveryEnabled = true
        };
        _eventTypesByRoutingKey = GetIntegrationEventTypes();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConsumeAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "RabbitMQ integration event consumer failed.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private async Task ConsumeAsync(CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(_options.QueueName);

        await using var connection =
            await _connectionFactory.CreateConnectionAsync(cancellationToken);
        await using var channel =
            await connection.CreateChannelAsync(cancellationToken: cancellationToken);

        await channel.ExchangeDeclareAsync(
            exchange: _options.ExchangeName,
            type: ExchangeType.Direct,
            durable: true,
            autoDelete: false,
            cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(
            queue: _options.QueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            cancellationToken: cancellationToken);
        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: 1,
            global: false,
            cancellationToken: cancellationToken);

        foreach (var routingKey in _eventTypesByRoutingKey.Keys)
        {
            await channel.QueueBindAsync(
                queue: _options.QueueName,
                exchange: _options.ExchangeName,
                routingKey: routingKey,
                cancellationToken: cancellationToken);
        }

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += (_, delivery) =>
            HandleDeliveryAsync(channel, delivery, cancellationToken);

        await channel.BasicConsumeAsync(
            queue: _options.QueueName,
            autoAck: false,
            consumer: consumer,
            cancellationToken: cancellationToken);

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation(
                "Consuming integration events from RabbitMQ queue {QueueName}.",
                _options.QueueName);
        }
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
    }

    private async Task HandleDeliveryAsync(
        IChannel channel,
        BasicDeliverEventArgs delivery,
        CancellationToken cancellationToken)
    {
        if (!_eventTypesByRoutingKey.TryGetValue(delivery.RoutingKey, out var eventType))
        {
            _logger.LogError(
                "No integration event type is registered for routing key {RoutingKey}.",
                delivery.RoutingKey);
            await channel.BasicNackAsync(
                delivery.DeliveryTag,
                multiple: false,
                requeue: false,
                cancellationToken);
            return;
        }

        INotification? integrationEvent;
        try
        {
            integrationEvent = JsonSerializer.Deserialize(
                delivery.Body.Span,
                eventType,
                SerializerOptions) as INotification;
        }
        catch (JsonException exception)
        {
            _logger.LogError(
                exception,
                "Integration event message {MessageId} could not be deserialized.",
                delivery.BasicProperties.MessageId);
            await channel.BasicNackAsync(
                delivery.DeliveryTag,
                multiple: false,
                requeue: false,
                cancellationToken);
            return;
        }

        if (integrationEvent is null)
        {
            _logger.LogError(
                "Integration event message {MessageId} deserialized to null.",
                delivery.BasicProperties.MessageId);
            await channel.BasicNackAsync(
                delivery.DeliveryTag,
                multiple: false,
                requeue: false,
                cancellationToken);
            return;
        }

        if (integrationEvent is PlanningRequestedIntegrationEvent or PlacesConfirmedIntegrationEvent)
        {
            // These events are published by Core for the agent, not handled by Core.
            await channel.BasicAckAsync(
                delivery.DeliveryTag,
                multiple: false,
                cancellationToken);
            return;
        }

        try
        {
            await using var scope = _serviceScopeFactory.CreateAsyncScope();
            var publisher = scope.ServiceProvider.GetRequiredService<IPublisher>();
            await publisher.Publish(integrationEvent, cancellationToken);
            await channel.BasicAckAsync(
                delivery.DeliveryTag,
                multiple: false,
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Integration event message {MessageId} failed during handler dispatch.",
                delivery.BasicProperties.MessageId);
            await channel.BasicNackAsync(
                delivery.DeliveryTag,
                multiple: false,
                requeue: true,
                cancellationToken);
        }
    }

    private static Dictionary<string, Type> GetIntegrationEventTypes()
        => typeof(IntegrationEvent).Assembly.GetTypes()
            .Where(eventType =>
                eventType != typeof(IntegrationEvent)
                && !eventType.IsAbstract
                && typeof(IntegrationEvent).IsAssignableFrom(eventType))
            .ToDictionary(
                EventRoutingKey.FromType,
                eventType => eventType,
                StringComparer.Ordinal);
}
