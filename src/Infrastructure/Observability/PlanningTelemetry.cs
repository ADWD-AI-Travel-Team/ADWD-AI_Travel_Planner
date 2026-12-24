using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace AITravelPlanner.Infrastructure.Observability;

/// <summary>Payload-free planning instrumentation. IDs belong on spans, never metric labels.</summary>
public static class PlanningTelemetry
{
    public const string SourceName = "AITravelPlanner.Planning";
    public const string LogCategory = "AITravelPlanner.Observability";
    public static readonly ActivitySource Source = new(SourceName);
    public static readonly Meter Meter = new(SourceName);
    private static readonly Counter<long> Tools = Meter.CreateCounter<long>("planning_tool_attempts_total");
    private static readonly Counter<long> Validations = Meter.CreateCounter<long>("planning_validation_attempts_total");
    private static readonly Counter<long> Violations = Meter.CreateCounter<long>("planning_validator_violations_total");
    private static readonly Histogram<double> Duration = Meter.CreateHistogram<double>("planning_operation_seconds", "s");

    public static string EnvironmentName => System.Environment.GetEnvironmentVariable("PLANNING_ENVIRONMENT") switch
    {
        "production" => "production",
        "exercise" => "exercise",
        "test" => "test",
        _ => "development"
    };

    public static Operation Start(string name, Guid? runId = null, Guid? planningSessionId = null)
        => new(name, runId, planningSessionId);

    public static void RecordTool(string tool, string structure, string outcome)
        => Tools.Add(1, new TagList
        {
            { "environment", EnvironmentName }, { "tool", tool },
            { "structure", structure }, { "outcome", outcome }
        });

    public static void RecordValidation(string phase, bool valid, IEnumerable<string> rules)
    {
        Validations.Add(1, new TagList
        {
            { "environment", EnvironmentName }, { "phase", phase },
            { "outcome", valid ? "passed" : "blocked" }
        });
        foreach (var rule in rules)
        {
            var safeRule = rule is "V1" or "V2" or "V3" or "V4" or "V5" ? rule : "guard";
            Violations.Add(1, new TagList
            {
                { "environment", EnvironmentName }, { "phase", phase }, { "rule", safeRule }
            });
        }
    }

    public sealed class Operation : IDisposable
    {
        private readonly Activity? _activity;
        private readonly long _started = Stopwatch.GetTimestamp();
        private readonly string _name;
        private string _outcome = "error";
        private bool _disposed;

        internal Operation(string name, Guid? runId, Guid? sessionId)
        {
            _name = name;
            _activity = Source.StartActivity(name, ActivityKind.Internal,
                Activity.Current?.Context ?? default, tags: new ActivityTagsCollection
            {
                { "runId", runId?.ToString("D") },
                { "planningSessionId", sessionId?.ToString("D") },
                { "environment", EnvironmentName }, { "outcome", "running" }
            });
        }

        public void Set(string key, object? value) => _activity?.SetTag(key, value);

        public void Complete(string outcome, string structureStatus = "not-applicable")
        {
            _outcome = outcome;
            _activity?.SetTag("outcome", outcome);
            _activity?.SetTag("structureStatus", structureStatus);
            _activity?.SetStatus(outcome is "success" or "passed" ? ActivityStatusCode.Ok : ActivityStatusCode.Error);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            var elapsed = Stopwatch.GetElapsedTime(_started).TotalSeconds;
            _activity?.SetTag("durationMs", elapsed * 1000);
            _activity?.SetTag("outcome", _outcome);
            Duration.Record(elapsed, new TagList
            {
                { "environment", EnvironmentName }, { "operation", _name }, { "outcome", _outcome }
            });
            _activity?.Dispose();
        }
    }
}
