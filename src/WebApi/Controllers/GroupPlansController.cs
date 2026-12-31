using System.Text.Json;
using System.Text.Json.Serialization;
using Application.Abstractions.Storage;
using AITravelPlanner.Application.Auth;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;

namespace AITravelPlanner.WebApi.Controllers;

[Route("groups/{groupId:guid}")]
public sealed class GroupPlansController(
    IGroupPlanStore groupPlans,
    IAuthService authService,
    IAntiforgery antiforgery,
    IConfiguration configuration)
    : GroupApiControllerBase(authService, antiforgery, configuration)
{
    private static readonly JsonSerializerOptions RequestOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    [HttpGet("saved-plans")]
    [EndpointSummary("List saved group plans for the caller's group")]
    [Produces("application/json", "application/problem+json")]
    public async Task<IActionResult> SavedPlans(Guid groupId, CancellationToken cancellationToken)
    {
        SetNoStore();
        var caller = await GetCallerAsync(cancellationToken);
        if (caller is null)
            return CreateProblem(401, "unauthenticated", "A valid enabled session is required.");
        if (RejectUnknownQuery() is { } queryError)
            return queryError;
        if (RejectUnexpectedBody() is { } bodyError)
            return bodyError;

        var outcome = await groupPlans.ListSavedPlansAsync(caller.Value.AccountId, groupId, cancellationToken);
        if (outcome is null)
            return CreateProblem(404, "group-not-found", "The group is unavailable.");
        if (!outcome.IsSuccess)
            return CreateProblem(outcome.StatusCode, outcome.Code!, outcome.Detail!);

        var value = outcome.Value!;
        return Ok(new
        {
            groupId = value.GroupId,
            groupRevision = value.GroupRevision,
            pinnedScheduleId = value.PinnedScheduleId,
            items = value.Items.Select(item => new
            {
                scheduleId = item.ScheduleId,
                ownerAccountId = item.OwnerAccountId,
                ownerAlias = item.OwnerAlias,
                groupName = item.GroupName,
                creationMode = item.CreationMode,
                dates = item.Dates,
                dayCount = item.DayCount,
                stopCount = item.StopCount,
                savedRevision = item.SavedRevision,
                savedAt = item.SavedAt,
                hasUnsavedWorkingChanges = item.HasUnsavedWorkingChanges,
                isPinned = item.IsPinned
            })
        });
    }

    [HttpGet("pinned-plan")]
    [EndpointSummary("Read the group's currently pinned saved plan")]
    [Produces("application/json", "application/problem+json")]
    public async Task<IActionResult> PinnedPlan(Guid groupId, CancellationToken cancellationToken)
    {
        SetNoStore();
        var caller = await GetCallerAsync(cancellationToken);
        if (caller is null)
            return CreateProblem(401, "unauthenticated", "A valid enabled session is required.");
        if (RejectUnknownQuery() is { } queryError)
            return queryError;
        if (RejectUnexpectedBody() is { } bodyError)
            return bodyError;

        var list = await groupPlans.ListSavedPlansAsync(caller.Value.AccountId, groupId, cancellationToken);
        if (list is null)
            return CreateProblem(404, "group-not-found", "The group is unavailable.");
        if (!list.IsSuccess)
            return CreateProblem(list.StatusCode, list.Code!, list.Detail!);

        return Ok(new
        {
            groupId,
            groupRevision = list.Value!.GroupRevision,
            pinnedScheduleId = list.Value.PinnedScheduleId
        });
    }

    [HttpPut("pinned-plan")]
    [EndpointSummary("Pin a saved plan for the group, or unpin it with null")]
    [Produces("application/json", "application/problem+json")]
    [RequestSizeLimit(65536)]
    public async Task<IActionResult> PinPlan(
        Guid groupId,
        [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken,
        CancellationToken cancellationToken)
    {
        SetNoStore();
        var caller = await GetCallerAsync(cancellationToken);
        if (caller is null)
            return CreateProblem(401, "unauthenticated", "A valid enabled session is required.");
        var securityError = await ValidateMutationSecurityAsync(csrfToken);
        if (securityError is not null)
            return securityError;
        if (RejectUnknownQuery() is { } queryError)
            return queryError;

        JsonDocument document;
        try
        {
            document = await JsonDocument.ParseAsync(Request.Body, cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            return CreateProblem(400, "invalid-json", "The request body does not match the expected JSON shape.");
        }

        using (document)
        {
            if (!TryDeserializeBody<PinPlanRequest>(
                    document.RootElement,
                    new HashSet<string>(StringComparer.Ordinal) { "scheduleId", "expectedGroupRevision" },
                    out var request,
                    out var parseError))
                return parseError!;

            if (request!.ExpectedGroupRevision < 1)
                return CreateProblem(400, "invalid-json", "expectedGroupRevision must be at least 1.");

            var outcome = await groupPlans.PinPlanAsync(
                caller.Value.AccountId,
                groupId,
                request.ScheduleId,
                request.ExpectedGroupRevision,
                cancellationToken);
            if (!outcome.IsSuccess)
            {
                var status = outcome.StatusCode;
                return CreateProblem(status, outcome.Code!, outcome.Detail!);
            }

            var value = outcome.Value!;
            return Ok(new
            {
                groupId = value.GroupId,
                groupRevision = value.GroupRevision,
                pinnedScheduleId = value.PinnedScheduleId,
                alreadyPinned = value.AlreadyPinned
            });
        }
    }

    private sealed record PinPlanRequest(Guid? ScheduleId, long ExpectedGroupRevision);
}
