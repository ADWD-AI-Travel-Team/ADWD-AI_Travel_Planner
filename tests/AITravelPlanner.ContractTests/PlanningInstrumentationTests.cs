using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Text;
using AITravelPlanner.Application.Graph1;
using AITravelPlanner.Application.Mcp;
using AITravelPlanner.Infrastructure.Observability;
using AITravelPlanner.WebApi.Controllers;
using Domain.Shared;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;

namespace AITravelPlanner.ContractTests;

public sealed class PlanningInstrumentationTests
{
    [Theory]
    [InlineData("success", "get_travel_time", "valid", "success", 200)]
    [InlineData("invalid-arguments", "get_travel_time", "invalid", "invalid-input", 400)]
    [InlineData("duplicate-envelope", "get_travel_time", "invalid", "invalid-input", 400)]
    [InlineData("missing-arguments", "get_travel_time", "invalid", "invalid-input", 400)]
    [InlineData("unknown", "unknown", "invalid", "invalid-input", 400)]
    [InlineData("data-failure", "get_travel_time", "not-evaluated", "failed", 503)]
    [InlineData("transport-failure", "get_travel_time", "not-evaluated", "failed", 0)]
    [InlineData("invalid-output", "get_travel_time", "invalid", "invalid-output", 200)]
    [InlineData("operation-rejected", "get_travel_time", "not-evaluated", "failed", 403)]
    public async Task Reserved_tool_attempt_records_one_payload_free_schema_verdict(
        string scenario, string expectedTool, string structure, string outcome, int status)
    {
        var runId = Guid.NewGuid();
        var activities = new List<Activity>();
        using var listener = Listen(runId, activities);
        var measurements = new List<(long Count, Dictionary<string, object?> Tags)>();
        using var meter = new MeterListener
        {
            InstrumentPublished = (instrument, meterListener) =>
            {
                if (instrument.Meter.Name == PlanningTelemetry.SourceName
                    && instrument.Name == "planning_tool_attempts_total")
                    meterListener.EnableMeasurementEvents(instrument);
            }
        };
        meter.SetMeasurementEventCallback<long>((_, count, tags, _) =>
        {
            if (Activity.Current?.GetTagItem("runId") as string == runId.ToString("D"))
                measurements.Add((count, tags.ToArray().ToDictionary(tag => tag.Key, tag => tag.Value)));
        });
        meter.Start();

        var service = new ToolService(scenario);
        var guard = new Guard { RejectOperation = scenario == "operation-rejected" };
        var controller = CreateController(runId, scenario, service, guard);
        if (scenario == "transport-failure")
            await Assert.ThrowsAsync<IOException>(() => controller.Invoke(CancellationToken.None));
        else
            Assert.Equal(status, Assert.IsType<ObjectResult>(
                await controller.Invoke(CancellationToken.None), exactMatch: false).StatusCode);

        var activity = Assert.Single(activities);
        Assert.Equal("backend.tool", activity.OperationName);
        Assert.Equal(expectedTool, activity.GetTagItem("tool.name"));
        Assert.Equal(structure, activity.GetTagItem("structureStatus"));
        Assert.Equal(outcome, activity.GetTagItem("outcome"));
        Assert.Equal(1, guard.Reservations);
        var measurement = Assert.Single(measurements);
        Assert.Equal(1L, measurement.Count);
        Assert.Equal(expectedTool, measurement.Tags["tool"]);
        Assert.Equal(structure, measurement.Tags["structure"]);
        Assert.Equal(outcome, measurement.Tags["outcome"]);
        Assert.DoesNotContain("runId", measurement.Tags.Keys);
        Assert.DoesNotContain("planningSessionId", measurement.Tags.Keys);
        var emitted = string.Join(" ", activity.TagObjects.Select(tag => $"{tag.Key}={tag.Value}"));
        Assert.DoesNotContain("private-place", emitted);
        Assert.DoesNotContain("synthetic-secret", emitted);
        Assert.DoesNotContain("synthetic-capability", emitted);
        Assert.DoesNotContain("untrusted-tool", emitted);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Unauthenticated_or_unreserved_requests_do_not_enter_tool_denominator(bool missingSecret)
    {
        var runId = Guid.NewGuid();
        var activities = new List<Activity>();
        using var listener = Listen(runId, activities);
        var guard = new Guard { RejectReservation = !missingSecret };
        var controller = CreateController(runId, "success", new ToolService("success"), guard);
        if (missingSecret)
            controller.Request.Headers.Remove("X-MCP-Secret-Key");

        var response = Assert.IsType<ObjectResult>(await controller.Invoke(CancellationToken.None), exactMatch: false);

        Assert.Equal(missingSecret ? 401 : 403, response.StatusCode);
        Assert.Empty(activities);
        Assert.Equal(missingSecret ? 0 : 1, guard.Reservations);
    }

    private static ActivityListener Listen(Guid runId, List<Activity> activities)
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == PlanningTelemetry.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = activity =>
            {
                if (activity.GetTagItem("runId") as string == runId.ToString("D"))
                    activities.Add(activity);
            }
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }

    private static McpToolsController CreateController(
        Guid runId, string scenario, IMcpToolService service, IGraph1McpGuard guard)
    {
        var arguments = scenario == "invalid-arguments" ? "{}"
            : """{"fromPlaceIds":["private-place"],"toPlaceIds":["private-place-2"]}""";
        var name = scenario == "unknown" ? "untrusted-tool" : "get_travel_time";
        var body = $$"""{"runId":"{{runId:D}}","toolName":"{{name}}","arguments":{{arguments}}}""";
        if (scenario == "duplicate-envelope")
            body = body[..^1] + ",\"arguments\":{}}";
        if (scenario == "missing-arguments")
            body = $$"""{"runId":"{{runId:D}}","toolName":"{{name}}"}""";
        var context = new DefaultHttpContext();
        context.Request.Scheme = "https";
        context.Request.ContentType = "application/json";
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        context.Request.Headers["X-MCP-Secret-Key"] = "synthetic-secret";
        context.Request.Headers["X-Run-Capability"] = "synthetic-capability";
        context.Request.Headers["X-Lease-Id"] = Guid.NewGuid().ToString("D");
        context.Request.Headers["X-Fencing-Token"] = "1";
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Graph1:WorkerSecret"] = "synthetic-secret" }).Build();
        return new McpToolsController(null!, service, guard, configuration)
        {
            ControllerContext = new ControllerContext { HttpContext = context }
        };
    }

    private sealed class Guard : IGraph1McpGuard
    {
        public bool HasCatalogLock => false;
        public bool RejectReservation { get; init; }
        public bool RejectOperation { get; init; }
        public int Reservations { get; private set; }
        public Task<Result> ReserveAsync(Graph1McpCredentials credentials, CancellationToken cancellationToken)
        {
            Reservations++;
            return Task.FromResult(RejectReservation ? Rejected() : Result.Success());
        }
        public Task<Result> BeginOperationAsync(Graph1McpCredentials credentials, CancellationToken cancellationToken,
            bool lockCatalog = false, bool allowReady = false)
            => Task.FromResult(RejectOperation ? Rejected() : Result.Success());
        public Task<Result> CompleteOperationAsync(bool commit, CancellationToken cancellationToken)
            => Task.FromResult(Result.Success());
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        private static Result Rejected() => Result.Failure(new Error(
            "https://ai-travel.example/problems/run-capability-invalid", "Rejected.", "run-capability-invalid"));
    }

    private sealed class ToolService(string scenario) : IMcpToolService
    {
        public Task<Result<McpTravelResult>> GetTravelTimeAsync(
            Guid runId, McpTravelRequest request, CancellationToken cancellationToken)
        {
            if (scenario == "transport-failure")
                throw new IOException("private transport detail");
            if (scenario == "data-failure")
                return Task.FromResult(Result.Failure<McpTravelResult>(new Error(
                    "https://ai-travel.example/problems/tool-data-unavailable", "Private detail.", "tool-data-unavailable")));
            return Task.FromResult(Result.Success(new McpTravelResult(
                scenario == "invalid-output" ? null! : [new McpTravelDuration("private-place", "private-place-2", 10)])));
        }
        public Task<Result> RegisterAttemptAsync(Guid runId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<Result<McpProfileResult>> GetProfileAsync(Guid runId, string member, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<Result<McpPlaceSearchResult>> SearchPlacesAsync(Guid runId, McpPlaceSearchRequest request, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<Result<McpMenuResult>> GetMenuAsync(Guid runId, string place, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<Result<McpWeatherResult>> GetWeatherAsync(Guid runId, McpWeatherRequest request, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<Result<McpCostResult>> ComputeCostAsync(Guid runId, IReadOnlyList<McpScheduleDay> days, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<Result<McpValidationResult>> ValidatePlanAsync(Guid runId, IReadOnlyList<McpScheduleDay> days, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
