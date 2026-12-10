using System.Text.Json;
using AITravelPlanner.Application.Auth;
using AITravelPlanner.Application.Groups;
using AITravelPlanner.WebApi.Contracts.Groups;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AITravelPlanner.WebApi.Controllers;

[Route("group-invitations")]
public sealed class GroupInvitationsController(
    IGroupService groupService,
    IAuthService authService,
    IAntiforgery antiforgery,
    IConfiguration configuration)
    : GroupApiControllerBase(authService, antiforgery, configuration)
{
    [HttpPost("preview")]
    [AllowAnonymous]
    [Consumes("application/json")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(InvitationPreviewResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Preview(
        [FromBody] JsonElement body,
        CancellationToken cancellationToken)
    {
        SetNoStore();
        var queryFailure = RejectUnknownQuery();
        if (queryFailure is not null)
            return queryFailure;
        if (!TryDeserializeBody(
                body,
                new HashSet<string>(["token"], StringComparer.Ordinal),
                out InvitationTokenRequest? request,
                out var bodyFailure))
        {
            return bodyFailure!;
        }

        var result = await groupService.PreviewInvitationAsync(
            request!.Token,
            cancellationToken);
        if (!result.IsSuccess)
            return MapFailure(result);

        var value = result.Value!;
        return Ok(new InvitationPreviewResponse(
            value.GroupName,
            value.MemberCount,
            value.MaxMembers,
            value.ExpiresAt,
            value.JoinAvailable));
    }

    [HttpPost("accept")]
    [Consumes("application/json")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(GroupDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(GroupDetailResponse), StatusCodes.Status201Created)]
    public async Task<IActionResult> Accept(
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
                new HashSet<string>(["token"], StringComparer.Ordinal),
                out InvitationTokenRequest? request,
                out var bodyFailure))
        {
            return bodyFailure!;
        }

        if (!TryReadMutationContext(
                "POST:/group-invitations/accept",
                new { token = request!.Token },
                out var mutation,
                out var keyFailure))
        {
            return keyFailure!;
        }

        var result = await groupService.AcceptInvitationAsync(
            caller.Value.AccountId,
            caller.Value.SessionId,
            request.Token,
            mutation!,
            cancellationToken);
        if (!result.IsSuccess)
            return MapFailure(result);

        var response = ToResponse(result.Value!);
        return result.StatusCode == StatusCodes.Status201Created
            ? Created($"/groups/{response.GroupId:D}", response)
            : Ok(response);
    }

    private IActionResult AuthenticationRequired()
        => CreateProblem(
            StatusCodes.Status401Unauthorized,
            "authentication-required",
            "A valid enabled session is required.");

    private static GroupDetailResponse ToResponse(GroupDetailDto value)
        => new(
            value.GroupId,
            value.Name,
            value.Role,
            value.TotalBudgetVnd,
            value.CurrentMemberCapVnd,
            value.Revision,
            value.MemberCount,
            value.BudgetReady,
            value.CreatedAt,
            value.LowestMemberCapVnd,
            value.Members.Select(member => new GroupMemberResponse(
                member.DisplayName,
                member.Role,
                member.CapVnd,
                member.IsCurrentMember)).ToArray());
}
