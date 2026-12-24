using System.Diagnostics;
using AITravelPlanner.Infrastructure.Observability;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace AITravelPlanner.WebApi.Observability;

public static class PlanningObservability
{
    public static void AddPlanningObservability(this WebApplicationBuilder builder)
    {
        var resource = ResourceBuilder.CreateDefault().AddService("core-api")
            .AddAttributes(new Dictionary<string, object>
            {
                ["deployment.environment.name"] = PlanningTelemetry.EnvironmentName
            });
        var export = !string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]);
        builder.Services.AddOpenTelemetry()
            .WithTracing(tracing =>
            {
                tracing.SetResourceBuilder(resource).AddSource(PlanningTelemetry.SourceName)
                    .SetSampler(new AlwaysOnSampler())
                    .AddAspNetCoreInstrumentation(options =>
                    {
                        options.RecordException = false;
                        options.Filter = context => context.Request.Path.StartsWithSegments("/agent")
                            || context.Request.Path.StartsWithSegments("/mcp")
                            || context.Request.Path.StartsWithSegments("/schedules");
                    });
                if (export) tracing.AddOtlpExporter();
            })
            .WithMetrics(metrics =>
            {
                metrics.SetResourceBuilder(resource).AddMeter(PlanningTelemetry.SourceName);
                if (export) metrics.AddOtlpExporter();
            });
        builder.Logging.AddJsonConsole(options =>
        {
            options.IncludeScopes = true;
            options.UseUtcTimestamp = true;
            options.TimestampFormat = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";
        });
        builder.Logging.AddFilter<OpenTelemetryLoggerProvider>((category, level) =>
            category == PlanningTelemetry.LogCategory && level >= LogLevel.Information);
        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.SetResourceBuilder(resource);
            logging.IncludeScopes = true;
            logging.ParseStateValues = true;
            if (export) logging.AddOtlpExporter();
        });
        builder.Services.AddHostedService<PlanningActivityLogger>();
    }
}

/// <summary>Exports an explicit allowlist, never exception bodies or arbitrary span payloads.</summary>
internal sealed class PlanningActivityLogger(ILoggerFactory factory) : IHostedService, IDisposable
{
    private readonly ILogger _logger = factory.CreateLogger(PlanningTelemetry.LogCategory);
    private ActivityListener? _listener;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == PlanningTelemetry.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStarted = activity => Write(activity, "started"),
            ActivityStopped = activity => Write(activity, "completed")
        };
        ActivitySource.AddActivityListener(_listener);
        return Task.CompletedTask;
    }

    private void Write(Activity activity, string stage)
    {
        using var scope = _logger.BeginScope(new Dictionary<string, object?>
        {
            ["eventId"] = Guid.NewGuid().ToString("D"),
            ["service"] = "core-api",
            ["environment"] = PlanningTelemetry.EnvironmentName,
            ["runId"] = activity.GetTagItem("runId"),
            ["planningSessionId"] = activity.GetTagItem("planningSessionId"),
            ["traceId"] = activity.TraceId.ToString(),
            ["spanId"] = activity.SpanId.ToString(),
            ["durationMs"] = activity.GetTagItem("durationMs"),
            ["outcome"] = activity.GetTagItem("outcome"),
            ["structureStatus"] = activity.GetTagItem("structureStatus")
        });
        _logger.LogInformation("{eventName}", $"{activity.OperationName}.{stage}");
    }

    public Task StopAsync(CancellationToken cancellationToken) { Dispose(); return Task.CompletedTask; }
    public void Dispose() => _listener?.Dispose();
}
