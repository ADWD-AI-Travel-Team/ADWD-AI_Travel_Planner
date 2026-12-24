using System.Text.Json;
using System.Text.Json.Serialization;
using AITravelPlanner.Application.Auth;
using AITravelPlanner.Application.Schedules;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;

namespace AITravelPlanner.WebApi.Controllers;

[Route("schedules/{scheduleId:guid}/working-copy")]
public sealed class ScheduleWorkingCopiesController(
    IScheduleWorkingCopyStore store,
    IAuthService authService,
    IAntiforgery antiforgery,
    IConfiguration configuration)
    : GroupApiControllerBase(authService, antiforgery, configuration)
{
    private static readonly JsonSerializerOptions RequestOptions =
        new(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = false,
            AllowDuplicateProperties = false,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
        };
    private static readonly HashSet<string> AllowedProperties = new(StringComparer.Ordinal)
    {
        "expectedRevision", "days", "removedPinnedPlaceIds", "pinRemovalAcknowledged"
    };

    [HttpGet]
    [EndpointSummary("Read the current working copy of a saved group schedule")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Read(Guid scheduleId, CancellationToken cancellationToken)
    {
        SetNoStore();
        var caller = await GetCallerAsync(cancellationToken);
        if (caller is null)
            return CreateProblem(401, "unauthenticated", "A valid enabled session is required.");
        if (RejectUnknownQuery() is { } queryError)
            return queryError;
        if (Request.HasJsonContentType() || Request.ContentLength is > 0)
            return CreateProblem(400, "invalid-working-copy-request", "This endpoint does not accept a request body.");

        var outcome = await store.ReadAsync(
            caller.Value.AccountId, caller.Value.SessionId, scheduleId, cancellationToken);
        if (!outcome.IsSuccess)
            return MapFailure(outcome);
        return StatusCode(outcome.StatusCode, outcome.Value);
    }

    [HttpPut]
    [EndpointSummary("Replace the working copy at an expected revision")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    [RequestSizeLimit(262144)]
    public async Task<IActionResult> Update(
        Guid scheduleId,
        [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken,
        CancellationToken cancellationToken)
    {
        SetNoStore();
        var caller = await GetCallerAsync(cancellationToken);
        if (caller is null)
            return CreateProblem(401, "unauthenticated", "A valid enabled session is required.");
        if (await ValidateMutationSecurityAsync(csrfToken) is not null)
            return CreateProblem(403, "security-validation-failed", "The security token or request origin is invalid.");
        if (RejectUnknownQuery() is { } queryError)
            return queryError;
        if (!Request.HasJsonContentType())
            return CreateProblem(400, "invalid-working-copy-request", "The working copy request is invalid.");

        JsonDocument document;
        try
        {
            document = await JsonDocument.ParseAsync(Request.Body, cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            return CreateProblem(400, "invalid-working-copy-request", "The working copy request is invalid.");
        }

        using (document)
        {
            if (!TryDeserializeBody(document.RootElement, out var request, out _))
                return CreateProblem(400, "invalid-working-copy-request", "The working copy request is invalid.");
            if (!TryReadMutationContext("working-copy", Canonical(request!), out var mutation, out var keyError))
                return keyError!;

            var outcome = await store.UpdateAsync(
                caller.Value.AccountId,
                caller.Value.SessionId,
                scheduleId,
                mutation!.IdempotencyKey,
                request!,
                cancellationToken);
            if (outcome.Result.IsSuccess)
                return StatusCode(outcome.Result.StatusCode, outcome.Result.Value);

            var problem = MapFailure(outcome.Result);
            if (outcome.Conflict is { } conflict && problem is JsonResult { Value: ProblemDetails details })
            {
                details.Extensions["savedRevision"] = conflict.SavedRevision;
                details.Extensions["days"] = JsonSerializer.SerializeToElement(conflict.Days, JsonSerializerOptions.Web);
                details.Extensions["removedPinnedPlaceIds"] = JsonSerializer.SerializeToElement(
                    conflict.RemovedPinnedPlaceIds, JsonSerializerOptions.Web);
                details.Extensions["pinRemovalAcknowledged"] = conflict.PinRemovalAcknowledged;
                details.Extensions["updatedAt"] = conflict.UpdatedAt;
            }

            return problem;
        }
    }

    private static object Canonical(WorkingCopyUpdateRequest request)
        => new
        {
            expectedRevision = request.ExpectedRevision,
            days = request.Days,
            removedPinnedPlaceIds = request.RemovedPinnedPlaceIds,
            pinRemovalAcknowledged = request.PinRemovalAcknowledged
        };

    private static bool TryDeserializeBody(
        JsonElement body,
        out WorkingCopyUpdateRequest? request,
        out IActionResult? error)
    {
        request = default;
        error = null;
        if (body.ValueKind != JsonValueKind.Object
            || body.EnumerateObject().Select(property => property.Name)
                .Distinct(StringComparer.Ordinal).Count() != body.EnumerateObject().Count()
            || body.EnumerateObject().Any(property => !AllowedProperties.Contains(property.Name)))
            return false;

        try
        {
            request = JsonSerializer.Deserialize<WorkingCopyUpdateRequest>(
                body.GetRawText(), RequestOptions);
            return request is not null
                && request.Days is not null
                && request.RemovedPinnedPlaceIds is not null;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
