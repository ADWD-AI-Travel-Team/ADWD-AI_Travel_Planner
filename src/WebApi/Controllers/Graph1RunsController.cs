using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Net.Http;
using AITravelPlanner.Application.Auth;
using AITravelPlanner.Application.Graph1;
using Application.Abstractions.Storage;
using Domain.Shared;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;

namespace AITravelPlanner.WebApi.Controllers;

[Route("agent/runs")]
public sealed class Graph1RunsController(
    IGraph1RunAccess runAccess,
    IGraph1RunCreator runCreator,
    IGraph1ItineraryDraftReader itineraryDraftReader,
    AITravelPlanner.Application.Schedules.IGraph2ScheduleReader scheduleReader,
    IScheduleDraftStore draftStore,
    IAuthService authService,
    IAntiforgery antiforgery,
    IConfiguration configuration,
    TimeProvider timeProvider)
    : GroupApiControllerBase(authService, antiforgery, configuration)
{
    private static readonly JsonSerializerOptions DraftRequestOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    [HttpPost]
    [EndpointSummary("Start Graph 1 candidate discovery")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(JsonElement), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(JsonElement), StatusCodes.Status202Accepted)]
    [RequestSizeLimit(262144)]
    public async Task<IActionResult> Create(
        [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken, CancellationToken cancellationToken)
    {
        SetNoStore();
        var caller = await GetCallerAsync(cancellationToken);
        if (caller is null)
            return Failure(401, "unauthenticated", "A valid enabled session is required.");
        if (await ValidateMutationSecurityAsync(csrfToken) is not null)
            return Failure(403, "security-validation-failed", "The security token or request origin is invalid.");
        if (Request.Query.Count > 0 || !Request.HasJsonContentType())
            return Failure(400, "invalid-agent-request", "The run request is invalid.");
        using var reader = new StreamReader(Request.Body);
        var json = await reader.ReadToEndAsync(cancellationToken);
        var key = Request.Headers.TryGetValue("Idempotency-Key", out var keys) && keys.Count == 1
            ? keys[0] : null;
        var validated = Graph1CreateRequestValidator.Validate(json, key);
        if (validated.IsFailure)
            return MapGraphFailure(validated.Error);
        var result = await runCreator.CreateAsync(
            caller.Value.AccountId, caller.Value.SessionId, validated.Value, cancellationToken);
        if (result.IsFailure)
            return MapGraphFailure(result.Error);

        var runId = result.Value.RunId;
        var location = $"/agent/runs/{runId:D}";
        if (result.Value.Disposition == Graph1CreationDisposition.TerminalReplay)
        {
            Response.Headers.Location = location;
            return StatusCode(StatusCodes.Status303SeeOther);
        }
        if (result.Value.Disposition == Graph1CreationDisposition.InProgressReplay)
        {
            var problem = Failure(409, "run-in-progress", "The run is still collecting candidates.");
            if (problem is JsonResult { Value: ProblemDetails details })
                details.Extensions["runId"] = runId;
            return problem;
        }

        var started = result.Value.CommittedTimestamp
            ?? throw new InvalidOperationException("The Graph 1 commit time is unavailable.");
        while (true)
        {
            var current = await runAccess.ReadAsync(caller.Value.AccountId, caller.Value.SessionId, runId, cancellationToken);
            if (current.IsFailure)
                return MapGraphFailure(current.Error);
            var status = current.Value.GetProperty("status").GetString();
            if (status == "awaiting_candidate_confirmation")
            {
                var body = JsonNode.Parse(current.Value.GetRawText())!.AsObject();
                body.Remove("repairCount");
                Response.Headers.Location = location;
                return StatusCode(StatusCodes.Status201Created, body);
            }
            if (status == "failed")
            {
                var code = current.Value.GetProperty("error").GetProperty("code").GetString()
                    ?? throw new InvalidOperationException("The run failure code is unavailable.");
                return Failure(StatusForFailureCode(code), code, "Candidate discovery failed.");
            }
            if (status == "limit_reached")
            {
                Response.Headers.Location = location;
                return StatusCode(StatusCodes.Status303SeeOther);
            }
            var remaining = TimeSpan.FromSeconds(20) - timeProvider.GetElapsedTime(started);
            if (remaining <= TimeSpan.Zero)
                break;
            await Task.Delay(remaining < TimeSpan.FromMilliseconds(250) ? remaining : TimeSpan.FromMilliseconds(250),
                timeProvider, cancellationToken);
        }
        Response.Headers.Location = location;
        return StatusCode(StatusCodes.Status202Accepted, new { runId, status = "collecting_candidates" });
    }

    [HttpGet("{runId:guid}")]
    [EndpointSummary("Read a Graph 1 run")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(JsonElement), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid runId, CancellationToken cancellationToken)
    {
        SetNoStore();
        var caller = await GetCallerAsync(cancellationToken);
        if (caller is null)
            return Failure(401, "unauthenticated", "A valid enabled session is required.");
        if (Request.Query.Count > 0 || Request.ContentLength is > 0 || Request.Headers.ContainsKey("Transfer-Encoding"))
            return Failure(400, "invalid-agent-request", "The request is invalid.");
        var result = await runAccess.ReadAsync(caller.Value.AccountId, caller.Value.SessionId, runId, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : MapGraphFailure(result.Error);
    }

    [HttpGet]
    [EndpointSummary("List the current user's recent planning runs")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(JsonElement), StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        SetNoStore();
        var caller = await GetCallerAsync(cancellationToken);
        if (caller is null)
            return Failure(401, "unauthenticated", "A valid enabled session is required.");
        if (Request.Query.Count > 0 || Request.ContentLength is > 0 || Request.Headers.ContainsKey("Transfer-Encoding"))
            return Failure(400, "invalid-agent-request", "The request is invalid.");
        var result = await runAccess.ListAsync(
            caller.Value.AccountId, caller.Value.SessionId, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : MapGraphFailure(result.Error);
    }

    [HttpGet("{runId:guid}/itinerary-draft")]
    [EndpointSummary("Read a Graph 2 itinerary draft")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(JsonElement), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetItineraryDraft(Guid runId, CancellationToken cancellationToken)
    {
        SetNoStore();
        var caller = await GetCallerAsync(cancellationToken);
        if (caller is null)
            return Failure(401, "unauthenticated", "A valid enabled session is required.");
        if (Request.Query.Count > 0 || Request.ContentLength is > 0 || Request.Headers.ContainsKey("Transfer-Encoding"))
            return Failure(400, "invalid-agent-request", "The request is invalid.");

        var access = await runAccess.ReadAsync(
            caller.Value.AccountId, caller.Value.SessionId, runId, cancellationToken);
        if (access.IsFailure)
            return MapGraphFailure(access.Error);

        try
        {
            var draft = await itineraryDraftReader.ReadAsync(runId, cancellationToken);
            if (draft is null)
                return Failure(404, "draft-not-ready", "The itinerary draft is not available yet.");
            var identity = await scheduleReader.ReadAsync(runId, cancellationToken);
            var body = System.Text.Json.Nodes.JsonNode.Parse(draft.Value.GetRawText())!.AsObject();
            body["scheduleId"] = identity?.ScheduleId.ToString("D");
            body["revision"] = identity?.Revision;
            body["savedRevision"] = identity?.SavedRevision;
            return Ok(body);
        }
        catch (Exception exception) when (exception is HttpRequestException
            or JsonException or InvalidOperationException or FormatException or OverflowException)
        {
            return Failure(502, "draft-unavailable", "The itinerary draft could not be read.");
        }
    }

    [HttpPost("{runId:guid}/draft")]
    [EndpointSummary("Bind the run's first private schedule revision")]
    [EndpointDescription("Creates the run's schedule from the owner's reviewed days. Later edits use PUT /schedules/{scheduleId}/draft.")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(JsonElement), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(JsonElement), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(JsonElement), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(JsonElement), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(JsonElement), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(JsonElement), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(JsonElement), StatusCodes.Status409Conflict)]
    [RequestSizeLimit(262144)]
    public async Task<IActionResult> BindDraft(
        Guid runId, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken, CancellationToken cancellationToken)
    {
        SetNoStore();
        var caller = await GetCallerAsync(cancellationToken);
        if (caller is null)
            return Failure(401, "unauthenticated", "A valid enabled session is required.");
        if (await ValidateMutationSecurityAsync(csrfToken) is not null)
            return Failure(403, "security-validation-failed", "The security token or request origin is invalid.");
        if (Request.Query.Count > 0 || !Request.HasJsonContentType())
            return Failure(400, "invalid-draft-request", "The draft request is invalid.");
        JsonDocument document;
        try
        {
            document = await JsonDocument.ParseAsync(Request.Body, cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            return Failure(400, "invalid-draft-request", "The draft request is invalid.");
        }

        using (document)
        {
            BindDraftRequest? request;
            try
            {
                request = JsonSerializer.Deserialize<BindDraftRequest>(
                    document.RootElement.GetRawText(), DraftRequestOptions);
            }
            catch (JsonException)
            {
                return Failure(400, "invalid-draft-request", "The draft request is invalid.");
            }

            if (request is null || request.Days is null
                || request.Days.Count is < 1 or > 7
                || request.Days.Any(day => string.IsNullOrWhiteSpace(day.Date)
                    || day.Stops is null or { Count: < 1 or > 12 })
                || request.Days.Any(day => day.Stops.Any(stop =>
                    string.IsNullOrWhiteSpace(stop.PlaceId)
                    || string.IsNullOrWhiteSpace(stop.StartTime)
                    || string.IsNullOrWhiteSpace(stop.EndTime)
                    || stop.Items is null or { Count: < 1 })))
                return Failure(400, "invalid-draft-request", "The draft request is invalid.");

            var result = await draftStore.CreateAsync(
                caller.Value.AccountId, caller.Value.SessionId, runId, request.Days, cancellationToken);
            if (!result.IsSuccess)
                return Failure(result.StatusCode, result.Code!, result.Detail!);
            return StatusCode(result.StatusCode, new
            {
                scheduleId = result.Draft!.ScheduleId,
                revision = result.Draft.Revision,
                savedRevision = result.Draft.SavedRevision,
                days = JsonDocument.Parse(result.Draft.Days).RootElement
            });
        }
    }

    [HttpPost("{runId:guid}/candidate-confirmations")]
    [EndpointSummary("Save a Graph 1 candidate selection")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(JsonElement), StatusCodes.Status200OK)]
    [RequestSizeLimit(262144)]
    public async Task<IActionResult> Confirm(
        Guid runId, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken, CancellationToken cancellationToken)
    {
        SetNoStore();
        var caller = await GetCallerAsync(cancellationToken);
        if (caller is null)
            return Failure(401, "unauthenticated", "A valid enabled session is required.");
        if (await ValidateMutationSecurityAsync(csrfToken) is not null)
            return Failure(403, "security-validation-failed", "The security token or request origin is invalid.");
        if (Request.Query.Count > 0 || !Request.HasJsonContentType())
            return Failure(400, "invalid-candidate-confirmation", "The candidate selection is invalid.");
        JsonDocument document;
        try
        {
            document = await JsonDocument.ParseAsync(Request.Body, cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            return Failure(400, "invalid-candidate-confirmation", "The candidate selection is invalid.");
        }
        using (document)
        {
            var result = await runAccess.ConfirmAsync(
                caller.Value.AccountId, caller.Value.SessionId, runId, document.RootElement, cancellationToken);
            return result.IsSuccess ? Ok(result.Value) : MapGraphFailure(result.Error);
        }
    }

    private sealed record BindDraftRequest(IReadOnlyList<AITravelPlanner.Application.Schedules.SaveDay> Days);

    private JsonResult MapGraphFailure(Error error)
    {
        var code = error.Code.Split('/')[^1];
        var status = code switch
        {
            "unauthenticated" => 401,
            "group-membership-required" => 403,
            "run-not-found" => 404,
            "starting-place-not-found" => 404,
            "planning-context-changed" or "candidate-proposal-not-ready" or "candidate-confirmation-already-recorded" => 409,
            "idempotency-key-reused" => 409,
            "budget-not-configured" => 422,
            "provider-unavailable" => 503,
            "invalid-json" or "invalid-agent-request" => 400,
            "invalid-candidate-confirmation" => 400,
            _ => throw new InvalidOperationException("The Graph 1 run error is not mapped.")
        };
        return Failure(status, code, error.Message);
    }

    private static int StatusForFailureCode(string code) => code switch
    {
        "insufficient-candidates" => 422,
        "candidate-repair-limit" => 502,
        "candidate-time-limit" => 504,
        "candidate-catalog-changed" => 409,
        "candidate-tool-limit" or "provider-unavailable" or "model-input-too-large"
            or "worker-interrupted" or "candidate-dispatch-timeout" or "synthetic-fixture-required" => 503,
        _ => throw new InvalidOperationException("The Graph 1 failure code is not mapped.")
    };

    private JsonResult Failure(int status, string code, string detail)
    {
        var problem = new ProblemDetails
        {
            Type = $"https://ai-travel.example/problems/{code}",
            Title = status switch
            {
                400 => "Invalid request",
                401 => "Authentication required",
                403 => "Forbidden",
                404 => "Not found",
                409 => "Conflict",
                422 => "Unprocessable request",
                502 => "Bad gateway",
                503 => "Service unavailable",
                504 => "Gateway timeout",
                _ => "Internal error"
            },
            Status = status,
            Detail = detail,
            Instance = Request.Path
        };
        problem.Extensions["code"] = code;
        if (status == 401)
            Response.Headers.WWWAuthenticate = "Session";
        return new JsonResult(problem) { StatusCode = status, ContentType = "application/problem+json" };
    }
}
