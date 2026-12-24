using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using AITravelPlanner.Infrastructure.Observability;

namespace AITravelPlanner.ContractTests;

public sealed class PlanningTelemetrySafetyTests
{
    [Fact]
    public void Unfinished_operation_is_error_and_records_actual_duration_without_payloads()
    {
        var stopped = new ConcurrentBag<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == PlanningTelemetry.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = stopped.Add
        };
        ActivitySource.AddActivityListener(listener);
        var runId = Guid.NewGuid();
        using (PlanningTelemetry.Start("test.operation", runId)) { }
        var span = Assert.Single(stopped, item => item.GetTagItem("runId") as string == runId.ToString("D"));
        Assert.Equal("error", span.GetTagItem("outcome"));
        Assert.True(Convert.ToDouble(span.GetTagItem("durationMs")) >= 0);
        Assert.DoesNotContain(span.TagObjects, tag => tag.Key.Contains("password", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Metrics_exclude_run_and_member_identity_and_count_violations_separately()
    {
        var observations = new ConcurrentBag<(string Name, long Count, Dictionary<string, object?> Tags)>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (instrument.Meter.Name == PlanningTelemetry.SourceName)
                meterListener.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
            observations.Add((instrument.Name, value, tags.ToArray().ToDictionary(item => item.Key, item => item.Value))));
        listener.Start();
        PlanningTelemetry.RecordValidation("test-phase", false, ["V1", "V4", "V4"]);
        var blocked = observations.Where(item => item.Tags.GetValueOrDefault("phase") as string == "test-phase").ToArray();
        Assert.Equal(1, blocked.Where(item => item.Name == "planning_validation_attempts_total").Sum(item => item.Count));
        Assert.Equal(3, blocked.Where(item => item.Name == "planning_validator_violations_total").Sum(item => item.Count));
        Assert.All(blocked, item => Assert.DoesNotContain(item.Tags.Keys,
            key => key.Contains("Id", StringComparison.OrdinalIgnoreCase)));
    }
}
