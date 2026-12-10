using System.Text.Json;
using AITravelPlanner.Application.Auth;
using AITravelPlanner.Application.Groups;
using AITravelPlanner.WebApi.Contracts.Groups;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;

namespace AITravelPlanner.WebApi.Controllers;

[Route("me/active-group")]
public sealed class ActiveGroupController(
    IGroupService groupService,
    IAuthService authService,
    IAntiforgery antiforgery,
    IConfiguration configuration)
    : GroupApiControllerBase(authService, antiforgery, configuration)
{
    [HttpGet]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(ActiveGroupResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        SetNoStore();
        var caller = await GetCallerAsync(cancellationToken);
        if (caller is null)
            return AuthenticationRequired();
        var queryFailure = RejectUnknownQuery();
        if (queryFailure is not null)
            return queryFailure;

        var result = await groupService.GetActiveGroupAsync(
            caller.Value.AccountId,
            caller.Value.SessionId,
            cancellationToken);
        return result.IsSuccess
            ? Ok(new ActiveGroupResponse(result.Value))
            : MapFailure(result);
    }

    [HttpPut]
    [Consumes("application/json")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(ActiveGroupResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Set(
        [FromBody] JsonElement body,
        [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken,
        CancellationToken cancellationToken)
    {
        SetNoStore();
        var caller = await GetCallerAsync(cancellationToken);
        if (caller is null)
            return AuthenticationRequired();
        var securityFailure = await ValidateMutationSecurityAsync(csrfToken);
        if (securityFailure is not null)
            return securityFailure;
        var queryFailure = RejectUnknownQuery();
        if (queryFailure is not null)
            return queryFailure;
        if (!TryDeserializeBody(
                body,
                new HashSet<string>(["groupId"], StringComparer.Ordinal),
                out SetActiveGroupRequest? request,
                out var bodyFailure))
        {
            return bodyFailure!;
        }

        if (!TryReadMutationContext(
                "PUT:/me/active-group",
                new { groupId = request!.GroupId },
                out var mutation,
                out var keyFailure))
        {
            return keyFailure!;
        }

        var result = await groupService.SetActiveGroupAsync(
            caller.Value.AccountId,
            caller.Value.SessionId,
            request.GroupId,
            mutation!,
            cancellationToken);
        return result.IsSuccess
            ? Ok(new ActiveGroupResponse(result.Value))
            : MapFailure(result);
    }

    private IActionResult AuthenticationRequired()
        => CreateProblem(
            StatusCodes.Status401Unauthorized,
            "authentication-required",
            "A valid enabled session is required.");
}
