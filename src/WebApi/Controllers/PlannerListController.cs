using AITravelPlanner.Application.Auth;
using Application.Abstractions.Storage;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;

namespace AITravelPlanner.WebApi.Controllers;

[Route("planner")]
public sealed class PlannerListController(
    IScheduleDraftStore drafts,
    IAuthService authService,
    IAntiforgery antiforgery,
    IConfiguration configuration)
    : GroupApiControllerBase(authService, antiforgery, configuration)
{
    [HttpGet]
    [EndpointSummary("List the caller's plans and private drafts")]
    [Produces("application/json", "application/problem+json")]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        SetNoStore();
        var caller = await GetCallerAsync(cancellationToken);
        if (caller is null)
            return CreateProblem(401, "unauthenticated", "A valid enabled session is required.");
        if (RejectUnknownQuery() is { } queryError)
            return queryError;
        if (RejectUnexpectedBody() is { } bodyError)
            return bodyError;

        var list = await drafts.ListAsync(
            caller.Value.AccountId, caller.Value.SessionId, cancellationToken);
        if (list is null)
            return CreateProblem(401, "unauthenticated", "A valid enabled session is required.");

        return Ok(new
        {
            items = list.Items.Select(item => new
            {
                scheduleId = item.ScheduleId,
                creationMode = item.CreationMode,
                groupId = item.GroupId,
                groupName = item.GroupName,
                revision = item.Revision,
                savedRevision = item.SavedRevision,
                isSaved = item.IsSaved,
                isOwner = item.IsOwner,
                hasUnsavedChanges = item.HasUnsavedChanges,
                openedAt = item.OpenedAt,
                dates = item.Dates,
                dayCount = item.DayCount,
                stopCount = item.StopCount
            }),
            activeGroupId = list.ActiveGroupId
        });
    }
}
