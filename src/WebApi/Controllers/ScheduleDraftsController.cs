using System.Text.Json;
using System.Text.Json.Serialization;
using Application.Abstractions.Storage;
using AITravelPlanner.Application.Auth;
using AITravelPlanner.Application.Schedules;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;

namespace AITravelPlanner.WebApi.Controllers;

[Route("schedules/{scheduleId:guid}/draft")]
public sealed class ScheduleDraftsController(
    IScheduleDraftStore drafts,
    IGroupPlanStore groupPlans,
    IAuthService authService,
    IAntiforgery antiforgery,
    IConfiguration configuration)
    : GroupApiControllerBase(authService, antiforgery, configuration)
{
    private static readonly JsonSerializerOptions RequestOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    [HttpGet]
    [EndpointSummary("Read the owner's private schedule draft")]
    [Produces("application/json", "application/problem+json")]
    public async Task<IActionResult> Read(Guid scheduleId, CancellationToken cancellationToken)
    {
        SetNoStore();
        var caller = await GetCallerAsync(cancellationToken);
        if (caller is null)
            return Failure(401, "unauthenticated", "A valid enabled session is required.");
        if (RejectUnknownQuery() is { } queryError)
            return queryError;
        var draft = await drafts.ReadAsync(
            caller.Value.AccountId, caller.Value.SessionId, scheduleId, cancellationToken);
        return draft is null
            ? Failure(404, "draft-not-found", "The draft is unavailable.")
            : Ok(new
            {
                scheduleId = draft.ScheduleId,
                revision = draft.Revision,
                savedRevision = draft.SavedRevision,
                days = JsonDocument.Parse(draft.Days).RootElement,
                removedPinnedPlaceIds = JsonDocument.Parse(draft.RemovedPinnedPlaceIds).RootElement
            });
    }

    [HttpGet("/schedules/{scheduleId:guid}/context")]
    [EndpointSummary("Read the owner's planning context for a draft")]
    [Produces("application/json", "application/problem+json")]
    public async Task<IActionResult> Context(Guid scheduleId, CancellationToken cancellationToken)
    {
        SetNoStore();
        var caller = await GetCallerAsync(cancellationToken);
        if (caller is null)
            return Failure(401, "unauthenticated", "A valid enabled session is required.");
        if (RejectUnknownQuery() is { } queryError)
            return queryError;
        var context = await drafts.ReadContextAsync(
            caller.Value.AccountId, caller.Value.SessionId, scheduleId, cancellationToken);
        return context is null
            ? Failure(404, "draft-not-found", "The draft is unavailable.")
            : Ok(new
            {
                scheduleId = context.ScheduleId,
                creationMode = context.CreationMode,
                groupId = context.GroupId,
                groupName = context.GroupName,
                groupTotalVnd = context.GroupTotalVnd,
                dates = context.Dates,
                hours = new
                {
                    from = context.DailyStart.ToString("HH:mm"),
                    to = context.DailyEnd.ToString("HH:mm")
                },
                startingPointId = context.StartingPlaceId,
                members = context.Members.Select(member => new
                {
                    travelerAlias = member.TravelerAlias,
                    accountId = member.AccountId,
                    displayName = member.DisplayName,
                    capVnd = member.CapVnd,
                    isCurrentMember = member.IsCurrentMember
                })
            });
    }

    [HttpPut]
    [EndpointSummary("Persist the owner's edits as a new private revision")]
    [Produces("application/json", "application/problem+json")]
    [RequestSizeLimit(262144)]
    public async Task<IActionResult> Update(
        Guid scheduleId,
        [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken,
        CancellationToken cancellationToken)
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
            var body = document.RootElement;
            UpdateDraftRequest? request;
            try
            {
                request = JsonSerializer.Deserialize<UpdateDraftRequest>(body.GetRawText(), RequestOptions);
            }
            catch (JsonException)
            {
                return Failure(400, "invalid-draft-request", "The draft request is invalid.");
            }

            if (request is null || request.Revision < 1 || request.Days is null
                || request.Days.Count is < 1 or > 7
                || request.Days.Any(day => day.Stops is null or { Count: < 1 or > 12 })
                || request.Days.Any(day => day.Stops.Any(stop => stop.Items is null or { Count: < 1 })))
                return Failure(400, "invalid-draft-request", "The draft request is invalid.");

            var result = await drafts.UpdateAsync(
                caller.Value.AccountId,
                caller.Value.SessionId,
                scheduleId,
                request.Revision,
                request.Days,
                cancellationToken);
            if (!result.IsSuccess)
                return Failure(result.StatusCode, result.Code!, result.Detail!);
            return Ok(new
            {
                scheduleId = result.Draft!.ScheduleId,
                revision = result.Draft.Revision,
                savedRevision = result.Draft.SavedRevision,
                days = JsonDocument.Parse(result.Draft.Days).RootElement
            });
        }
    }

    [HttpDelete]
    [EndpointSummary("Discard the owner's never-saved private draft (soft archive)")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [Produces("application/problem+json")]
    public async Task<IActionResult> Archive(
        Guid scheduleId,
        [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken,
        CancellationToken cancellationToken)
    {
        SetNoStore();
        var caller = await GetCallerAsync(cancellationToken);
        if (caller is null)
            return Failure(401, "unauthenticated", "A valid enabled session is required.");
        var securityError = await ValidateMutationSecurityAsync(csrfToken);
        if (securityError is not null)
            return securityError;
        if (RejectUnknownQuery() is { } queryError)
            return queryError;
        if (RejectUnexpectedBody() is { } bodyError)
            return bodyError;

        var outcome = await groupPlans.ArchivePrivateDraftAsync(
            caller.Value.AccountId, caller.Value.SessionId, scheduleId, cancellationToken);
        if (!outcome.IsSuccess)
            return Failure(outcome.StatusCode, outcome.Code!, outcome.Detail!);
        return NoContent();
    }

    private sealed record UpdateDraftRequest(long Revision, IReadOnlyList<SaveDay> Days);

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
                _ => "Internal error"
            },
            Status = status,
            Detail = detail,
            Instance = Request.Path
        };
        problem.Extensions["code"] = code;
        return new JsonResult(problem)
        {
            StatusCode = status,
            ContentType = "application/problem+json"
        };
    }
}
