using System.Text.Json;
using Infrastructure.Outbox;
using Infrastructure.Persistence.Contexts;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Polly;
using Polly.Retry;
using Quartz;

namespace Infrastructure.BackgroundJobs;

[DisallowConcurrentExecution]
public sealed class OutboxProcessingBackgroundService : IJob
{
    private readonly AppDbContext _dbContext;
    private readonly IPublisher _publisher;
    private readonly ILogger<OutboxProcessingBackgroundService> _logger;
    private readonly ResiliencePipeline _retryPipeline;

    public OutboxProcessingBackgroundService(
        AppDbContext dbContext,
        IPublisher publisher,
        ILogger<OutboxProcessingBackgroundService> logger)
    {
        _dbContext = dbContext;
        _publisher = publisher;
        _logger = logger;
        _retryPipeline = new ResiliencePipelineBuilder()
            .AddRetry(new RetryStrategyOptions
            {
                MaxRetryAttempts = 3,
                Delay = TimeSpan.FromSeconds(1),
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                OnRetry = args =>
                {
                    _logger.LogWarning(
                        args.Outcome.Exception,
                        "Retrying failed outbox event publication.");
                    return default;
                }
            })
            .Build();
    }

    public async ValueTask Execute(
        IJobExecutionContext context,
        CancellationToken cancellationToken = default)
    {
        var messages = await _dbContext.OutboxMessages
            .Where(message => message.ProcessedOnUtc == null)
            .OrderBy(message => message.Error != null)
            .ThenBy(message => message.OccurredOnUtc)
            .Take(20)
            .ToListAsync(cancellationToken);

        foreach (var message in messages)
        {
            object? domainEvent;
            try
            {
                var eventType = Type.GetType(message.Type, throwOnError: false);
                if (eventType is null)
                {
                    MarkAsFailed(
                        message,
                        $"Type '{message.Type}' could not be loaded.");
                    _logger.LogError(
                        "Outbox message {OutboxMessageId} has an unresolvable event type.",
                        message.Id);
                    continue;
                }

                if (!typeof(INotification).IsAssignableFrom(eventType))
                {
                    MarkAsFailed(
                        message,
                        $"Type '{message.Type}' is not a MediatR notification.");
                    _logger.LogError(
                        "Outbox message {OutboxMessageId} does not contain a MediatR notification.",
                        message.Id);
                    continue;
                }

                domainEvent = JsonSerializer.Deserialize(message.PayLoad, eventType);
                if (domainEvent is null)
                {
                    MarkAsFailed(message, "Payload deserialization resulted in null.");
                    _logger.LogError(
                        "Outbox message {OutboxMessageId} deserialized to null.",
                        message.Id);
                    continue;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                MarkAsFailed(message, exception.ToString());
                _logger.LogError(
                    exception,
                    "Outbox message {OutboxMessageId} could not be deserialized.",
                    message.Id);
                continue;
            }

            try
            {
                await _retryPipeline.ExecuteAsync(
                    async token => await _publisher.Publish(domainEvent, token),
                    cancellationToken);
                message.ProcessedOnUtc = DateTime.UtcNow;
                message.Error = null;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                message.Error = exception.ToString();
                _logger.LogError(
                    exception,
                    "Outbox message {OutboxMessageId} failed after retries and remains pending.",
                    message.Id);
            }
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private static void MarkAsFailed(OutboxMessage message, string error)
    {
        message.Error = error;
        message.ProcessedOnUtc = DateTime.UtcNow;
    }
}
