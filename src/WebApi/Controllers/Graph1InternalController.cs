using System.Security.Cryptography;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AITravelPlanner.Application.Graph1;
using AITravelPlanner.Application.Schedules;
using Domain.Shared;
using Microsoft.AspNetCore.Mvc;

namespace AITravelPlanner.WebApi.Controllers;

[ApiController]
[Route("internal/agent/runs/{runId:guid}")]
public sealed class Graph1InternalController(
    IGraph1RunContextReader contextReader,
    IGraph1WorkerClaims workerClaims,
    IGraph1ProposalWriter proposalWriter,
    IGraph1CandidateCompletion candidateCompletion,
    IGraph1FailureRecorder failureRecorder,
    IGraph1RepairReservations repairReservations,
    IConfiguration configuration) : ControllerBase
{
    private static readonly JsonSerializerOptions InternalRequestJsonOptions =
        new(JsonSerializerDefaults.Web)
        {
            UnmappedMemberHandling =
                System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
        };
    [HttpPost("repair-reservations")]
    [EndpointSummary("Reserve an idempotent Graph 1 repair round")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(Graph1RepairReservationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [RequestSizeLimit(4096)]
    public async Task<IActionResult> ReserveRepair(Guid runId, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var authenticationFailure = AuthenticateWorker();
        if (authenticationFailure is not null)
            return authenticationFailure;
        if (!TryReadCredentials(runId, out var credentials))
            return Failure(StatusCodes.Status403Forbidden, "run-capability-invalid",
                "The run capability or lease is missing or invalid.");
        if (Request.Query.Count > 0 || !Request.HasJsonContentType())
            return InvalidInternalRequest();
        JsonDocument document;
        try
        {
            document = await JsonDocument.ParseAsync(Request.Body, cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            return InvalidInternalRequest();
        }
        using (document)
        {
            var body = document.RootElement;
            if (body.ValueKind != JsonValueKind.Object || body.EnumerateObject().Count() != 1
                || !body.TryGetProperty("attemptId", out var id) || id.ValueKind != JsonValueKind.String
                || !Guid.TryParseExact(id.GetString(), "D", out var attemptId)
                || attemptId == Guid.Empty
                || !string.Equals(id.GetString(), attemptId.ToString("D"), StringComparison.Ordinal))
                return InvalidInternalRequest();
            var result = await repairReservations.ReserveAsync(credentials!, attemptId, cancellationToken);
            return result.IsSuccess ? Ok(new Graph1RepairReservationResponse(result.Value)) : MapFailure(result.Error);
        }
    }

    [HttpPost("failures")]
    [EndpointSummary("Record a safe Graph 1 failure")]
    [Produces("application/problem+json")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [RequestSizeLimit(4096)]
    public async Task<IActionResult> RecordFailure(Guid runId, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var authenticationFailure = AuthenticateWorker();
        if (authenticationFailure is not null)
            return authenticationFailure;
        if (!TryReadCredentials(runId, out var credentials))
            return Failure(StatusCodes.Status403Forbidden, "run-capability-invalid",
                "The run capability or lease is missing or invalid.");
        if (Request.Query.Count > 0 || !Request.HasJsonContentType())
            return InvalidInternalRequest();
        JsonDocument document;
        try
        {
            document = await JsonDocument.ParseAsync(Request.Body, cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            return InvalidInternalRequest();
        }
        using (document)
        {
            var body = document.RootElement;
            if (body.ValueKind != JsonValueKind.Object || body.EnumerateObject().Count() != 1
                || !body.TryGetProperty("code", out var code) || code.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(code.GetString()))
                return InvalidInternalRequest();
            var result = await failureRecorder.RecordAsync(credentials!, code.GetString()!, cancellationToken);
            return result.IsSuccess ? NoContent() : MapFailure(result.Error);
        }
    }

    [HttpPost("lease-renewals")]
    [EndpointSummary("Renew a current Graph 1 worker lease")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(Graph1LeaseRenewalResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [RequestSizeLimit(4096)]
    public async Task<IActionResult> RenewLease(Guid runId, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var authenticationFailure = AuthenticateWorker();
        if (authenticationFailure is not null)
            return authenticationFailure;
        if (!TryReadCredentials(runId, out var credentials))
            return Failure(StatusCodes.Status403Forbidden, "run-capability-invalid",
                "The run capability or lease is missing or invalid.");
        if (Request.Query.Count > 0 || !Request.HasJsonContentType())
            return InvalidInternalRequest();

        JsonDocument document;
        try
        {
            document = await JsonDocument.ParseAsync(Request.Body, cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            return InvalidInternalRequest();
        }
        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || document.RootElement.EnumerateObject().Any())
            {
                return InvalidInternalRequest();
            }
        }

        var result = await workerClaims.RenewAsync(credentials!, cancellationToken);
        return result.IsSuccess ? Ok(new Graph1LeaseRenewalResponse(result.Value)) : MapFailure(result.Error);
    }

    [HttpPost("candidate-completions")]
    [EndpointSummary("Commit staged Graph 1 candidate snapshots")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(Graph1CompletionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [RequestSizeLimit(4096)]
    public async Task<IActionResult> CompleteCandidates(Guid runId, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var authenticationFailure = AuthenticateWorker();
        if (authenticationFailure is not null)
            return authenticationFailure;
        if (!TryReadCredentials(runId, out var credentials))
            return Failure(StatusCodes.Status403Forbidden, "run-capability-invalid",
                "The run capability or lease is missing or invalid.");
        if (Request.Query.Count > 0 || !Request.HasJsonContentType())
            return InvalidInternalRequest();

        JsonDocument document;
        try
        {
            document = await JsonDocument.ParseAsync(Request.Body, cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            return InvalidInternalRequest();
        }
        using (document)
        {
            var body = document.RootElement;
            if (body.ValueKind != JsonValueKind.Object || body.EnumerateObject().Count() != 1
                || !body.TryGetProperty("proposalVersion", out var version)
                || version.ValueKind != JsonValueKind.String
                || !Guid.TryParseExact(version.GetString(), "D", out var proposalVersion)
                || !string.Equals(version.GetString(), proposalVersion.ToString("D"), StringComparison.Ordinal))
            {
                return InvalidInternalRequest();
            }

            var result = await candidateCompletion.CompleteAsync(credentials!, proposalVersion, cancellationToken);
            return result.IsSuccess
                ? Ok(new Graph1CompletionResponse("awaiting_candidate_confirmation"))
                : MapFailure(result.Error);
        }
    }

    [HttpPost("proposal")]
    [EndpointSummary("Validate and store a Graph 1 candidate proposal")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(Graph1ProposalResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [RequestSizeLimit(262144)]
    public async Task<IActionResult> StoreProposal(Guid runId, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var authenticationFailure = AuthenticateWorker();
        if (authenticationFailure is not null)
            return authenticationFailure;
        if (!TryReadCredentials(runId, out var credentials))
            return Failure(StatusCodes.Status403Forbidden, "run-capability-invalid",
                "The run capability or lease is missing or invalid.");
        if (Request.Query.Count > 0 || !Request.HasJsonContentType())
            return InvalidInternalRequest();

        JsonDocument document;
        try
        {
            document = await JsonDocument.ParseAsync(Request.Body, cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            return InvalidInternalRequest();
        }

        using (document)
        {
            var result = await proposalWriter.StoreAsync(credentials!, document.RootElement, cancellationToken);
            return result.IsSuccess
                ? Ok(new Graph1ProposalResponse(result.Value))
                : MapFailure(result.Error);
        }
    }

    [HttpPost("claims")]
    [EndpointSummary("Claim a pending Graph 1 command")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(Graph1WorkerClaim), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    [RequestSizeLimit(4096)]
    public async Task<IActionResult> Claim(Guid runId, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var authenticationFailure = AuthenticateWorker();
        if (authenticationFailure is not null)
            return authenticationFailure;
        if (Request.Query.Count > 0 || !Request.HasJsonContentType())
            return InvalidInternalRequest();

        JsonDocument document;
        try
        {
            document = await JsonDocument.ParseAsync(Request.Body, cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            return InvalidInternalRequest();
        }

        using (document)
        {
            var body = document.RootElement;
            if (body.ValueKind != JsonValueKind.Object
                || body.EnumerateObject().Count() != 1
                || !body.TryGetProperty("commandId", out var id)
                || id.ValueKind != JsonValueKind.String
                || !Guid.TryParseExact(id.GetString(), "D", out var commandId)
                || !string.Equals(id.GetString(), commandId.ToString("D"), StringComparison.Ordinal))
            {
                return InvalidInternalRequest();
            }

            var result = await workerClaims.ClaimAsync(runId, commandId, cancellationToken);
            return result.IsSuccess ? Ok(result.Value) : MapFailure(result.Error);
        }
    }

    [HttpPost("graph2-claims")]
    [EndpointSummary("Claim a confirmed run for Graph 2")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(Graph1WorkerClaim), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [RequestSizeLimit(4096)]
    public async Task<IActionResult> ClaimGraph2(Guid runId, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var authenticationFailure = AuthenticateWorker();
        if (authenticationFailure is not null)
            return authenticationFailure;
        if (Request.Query.Count > 0 || !Request.HasJsonContentType())
            return InvalidInternalRequest();

        JsonDocument document;
        try
        {
            document = await JsonDocument.ParseAsync(Request.Body, cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            return InvalidInternalRequest();
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || document.RootElement.EnumerateObject().Any())
                return InvalidInternalRequest();

            var result = await workerClaims.ClaimGraph2Async(runId, cancellationToken);
            return result.IsSuccess ? Ok(result.Value) : MapFailure(result.Error);
        }
    }

    [HttpPost("itinerary-drafts")]
    [EndpointSummary("Store a Graph 2 itinerary as the run's private draft")]
    [EndpointDescription("Creates or advances the run's private schedule revision. It never publishes the schedule.")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [RequestSizeLimit(262144)]
    public async Task<IActionResult> StoreItineraryDraft(
        Guid runId,
        [FromServices] IGraph2DraftHandoff handoff,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var authenticationFailure = AuthenticateWorker();
        if (authenticationFailure is not null)
            return authenticationFailure;
        if (!TryReadCredentials(runId, out var credentials))
            return Failure(StatusCodes.Status403Forbidden, "run-capability-invalid",
                "The run capability or lease is missing or invalid.");
        if (Request.Query.Count > 0 || !Request.HasJsonContentType())
            return InvalidInternalRequest();

        JsonDocument document;
        try
        {
            document = await JsonDocument.ParseAsync(Request.Body, cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            return InvalidInternalRequest();
        }

        using (document)
        {
            var body = document.RootElement;
            if (body.ValueKind != JsonValueKind.Object
                || body.EnumerateObject().Select(property => property.Name)
                    .Distinct(StringComparer.Ordinal).Count() != body.EnumerateObject().Count()
                || !body.TryGetProperty("schemaVersion", out var schemaVersion)
                || !schemaVersion.TryGetInt32(out var version) || version != 1
                || !body.TryGetProperty("status", out var status)
                || status.ValueKind != JsonValueKind.String
                || status.GetString() is not ("draft_ready" or "limit_reached")
                || !body.TryGetProperty("warning", out var warning)
                || (warning.ValueKind != JsonValueKind.Null && warning.ValueKind != JsonValueKind.String)
                || !body.TryGetProperty("schedule", out var scheduleElement)
                || scheduleElement.ValueKind != JsonValueKind.Object
                || !scheduleElement.TryGetProperty("days", out var daysElement)
                || daysElement.ValueKind != JsonValueKind.Array
                || !body.TryGetProperty("counters", out var counters)
                || counters.ValueKind != JsonValueKind.Object
                || !counters.TryGetProperty("toolCalls", out var toolCalls)
                || !toolCalls.TryGetInt64(out var toolCallsValue) || toolCallsValue < 0
                || !counters.TryGetProperty("repairRounds", out var repairRounds)
                || !repairRounds.TryGetInt64(out var repairRoundsValue) || repairRoundsValue < 0
                || !counters.TryGetProperty("activeExecutionMs", out var activeMs)
                || !activeMs.TryGetInt64(out var activeMsValue) || activeMsValue < 0)
                return InvalidInternalRequest();

            IReadOnlyList<SaveDay>? days;
            try
            {
                days = JsonSerializer.Deserialize<IReadOnlyList<SaveDay>>(
                    daysElement.GetRawText(),
                    InternalRequestJsonOptions);
            }
            catch (JsonException)
            {
                return InvalidInternalRequest();
            }

            if (days is null || days.Count is < 1 or > 7
                || days.Any(day => day.Stops is null || day.Stops.Count is < 1 or > 12)
                || days.Any(day => day.Stops.Any(stop => stop.Items is null || stop.Items.Count < 1)))
                return InvalidInternalRequest();

            var outcome = await handoff.HandoffAsync(
                runId,
                credentials!.Capability,
                new HandoffRequest(
                    status.GetString()!,
                    warning.ValueKind == JsonValueKind.String ? warning.GetString() : null,
                    days,
                    toolCallsValue,
                    repairRoundsValue,
                    activeMsValue),
                cancellationToken);
            return outcome.IsSuccess
                ? Ok(new { scheduleId = outcome.ScheduleId, revision = outcome.Revision })
                : Failure(outcome.StatusCode, outcome.Code!, outcome.Detail!);
        }
    }

    [HttpGet("context")]
    [EndpointSummary("Read the authorized Graph 1 run context")]
    [EndpointDescription("Returns frozen dates and the daily window for a worker with a current run capability.")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(Graph1RunContext), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> GetContext(Guid runId, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var authenticationFailure = AuthenticateWorker();
        if (authenticationFailure is not null)
            return authenticationFailure;

        if (!Request.Headers.TryGetValue("X-Run-Capability", out var capability)
            || capability.Count != 1 || string.IsNullOrWhiteSpace(capability[0]))
        {
            return Failure(StatusCodes.Status403Forbidden, "run-capability-invalid",
                "The run capability is missing or invalid.");
        }

        if (Request.Query.Count > 0 || Request.ContentLength is > 0
            || Request.Headers.ContainsKey("Transfer-Encoding"))
        {
            return InvalidInternalRequest();
        }

        var result = await contextReader.ReadAsync(runId, capability[0]!, cancellationToken);
        if (result.IsSuccess)
            return Ok(result.Value);

        return MapFailure(result.Error);
    }

    private JsonResult MapFailure(Error error)
    {
        var code = error.Code.Split('/')[^1];
        var status = code switch
        {
            "run-capability-invalid" or "group-membership-required" => StatusCodes.Status403Forbidden,
            "invalid-internal-request" => StatusCodes.Status400BadRequest,
            "internal-run-not-found" => StatusCodes.Status404NotFound,
            "lease-not-current" or "planning-context-changed" or "command-not-claimable" =>
                StatusCodes.Status409Conflict,
            "proposal-not-current" or "candidate-catalog-changed" or "repair-limit-reached" => StatusCodes.Status409Conflict,
            "invalid-candidate-proposal" => StatusCodes.Status422UnprocessableEntity,
            "internal-dependency-unavailable" => StatusCodes.Status503ServiceUnavailable,
            _ => throw new InvalidOperationException("The Graph 1 context error is not mapped.")
        };
        return Failure(status, code, error.Message);
    }

    private bool TryReadCredentials(Guid runId, out Graph1McpCredentials? credentials)
    {
        credentials = null;
        if (!Request.Headers.TryGetValue("X-Run-Capability", out var capability)
            || capability.Count != 1 || string.IsNullOrWhiteSpace(capability[0])
            || !Request.Headers.TryGetValue("X-Lease-Id", out var lease)
            || lease.Count != 1 || !Guid.TryParseExact(lease[0], "D", out var leaseId)
            || !Request.Headers.TryGetValue("X-Fencing-Token", out var fence)
            || fence.Count != 1
            || !long.TryParse(fence[0], NumberStyles.None, CultureInfo.InvariantCulture, out var fencingToken)
            || fencingToken < 1)
        {
            return false;
        }
        var workerStage = "graph1";
        if (Request.Headers.TryGetValue("X-Worker-Stage", out var stageHeader))
        {
            if (stageHeader.Count != 1 || stageHeader[0] is not ("graph1" or "graph2"))
                return false;
            workerStage = stageHeader[0]!;
        }
        credentials = new Graph1McpCredentials(runId, leaseId, fencingToken, capability[0]!, workerStage);
        return true;
    }

    private JsonResult? AuthenticateWorker()
    {
        var configuredSecret = configuration["Graph1:WorkerSecret"];
        var mcpSecret = configuration["MCP:SecretKey"];
        if (Request.IsHttps && !string.IsNullOrWhiteSpace(configuredSecret)
            && (string.IsNullOrWhiteSpace(mcpSecret) || !SecretsMatch(configuredSecret, mcpSecret))
            && Request.Headers.TryGetValue("X-MCP-Secret-Key", out var suppliedSecret)
            && suppliedSecret.Count == 1
            && SecretsMatch(configuredSecret, suppliedSecret[0] ?? string.Empty))
        {
            return null;
        }

        Response.Headers.WWWAuthenticate = "Graph1Worker";
        return Failure(StatusCodes.Status401Unauthorized, "service-unauthenticated",
            "A valid worker credential is required.");
    }

    private JsonResult InvalidInternalRequest()
        => Failure(StatusCodes.Status400BadRequest, "invalid-internal-request",
            "The internal request is invalid.");

    private JsonResult Failure(int status, string code, string detail)
    {
        var problem = new ProblemDetails
        {
            Type = $"https://ai-travel.example/problems/{code}",
            Title = status switch
            {
                StatusCodes.Status400BadRequest => "Invalid request",
                StatusCodes.Status401Unauthorized => "Authentication required",
                StatusCodes.Status403Forbidden => "Forbidden",
                StatusCodes.Status404NotFound => "Not found",
                StatusCodes.Status422UnprocessableEntity => "Invalid proposal",
                StatusCodes.Status503ServiceUnavailable => "Dependency unavailable",
                _ => "Conflict"
            },
            Status = status,
            Detail = detail,
            Instance = Request.Path
        };
        problem.Extensions["code"] = code;
        return new JsonResult(problem) { StatusCode = status, ContentType = "application/problem+json" };
    }

    /// <summary>Identifies the stored candidate proposal version.</summary>
    public sealed record Graph1ProposalResponse(Guid ProposalVersion);

    /// <summary>Reports that candidate snapshots are ready for confirmation.</summary>
    public sealed record Graph1CompletionResponse(string Status);

    /// <summary>Reports the renewed worker lease expiry.</summary>
    public sealed record Graph1LeaseRenewalResponse(DateTimeOffset ExpiresAt);

    /// <summary>Reports the reserved repair round.</summary>
    public sealed record Graph1RepairReservationResponse(int RepairRound);

    private static bool SecretsMatch(string first, string second)
        => CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(first)),
            SHA256.HashData(Encoding.UTF8.GetBytes(second)));
}
