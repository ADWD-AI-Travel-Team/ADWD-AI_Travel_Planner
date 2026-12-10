using System.Text.Json;
using AITravelPlanner.Application.Auth;
using AITravelPlanner.Application.Groups;
using AITravelPlanner.WebApi.Contracts.Groups;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;

namespace AITravelPlanner.WebApi.Controllers;

[Route("groups")]
public sealed class GroupsController(
    IGroupService groupService,
    IAuthService authService,
    IAntiforgery antiforgery,
    IConfiguration configuration)
    : GroupApiControllerBase(authService, antiforgery, configuration)
{
    [HttpPost]
    [Consumes("application/json")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(GroupDetailResponse), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateGroup(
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
                new HashSet<string>(["name", "totalBudgetVnd"], StringComparer.Ordinal),
                out CreateGroupRequest? request,
                out var bodyFailure))
        {
            return bodyFailure!;
        }

        var fingerprintBody = new
        {
            name = request!.Name?.Trim(),
            totalBudgetVnd = request.TotalBudgetVnd
        };
        if (!TryReadMutationContext(
                "POST:/groups",
                fingerprintBody,
                out var mutation,
                out var keyFailure))
        {
            return keyFailure!;
        }

        var result = await groupService.CreateGroupAsync(
            caller.Value.AccountId,
            caller.Value.SessionId,
            request.Name,
            request.TotalBudgetVnd,
            mutation!,
            cancellationToken);
        if (!result.IsSuccess)
            return MapFailure(result);

        var response = ToResponse(result.Value!);
        return CreatedAtAction(
            nameof(GetGroup),
            new { groupId = response.GroupId.ToString("D") },
            response);
    }

    [HttpGet]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(GroupListResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetGroups(CancellationToken cancellationToken)
    {
        SetNoStore();
        var caller = await GetCallerAsync(cancellationToken);
        if (caller is null)
            return AuthenticationRequired();
        var queryFailure = RejectUnknownQuery();
        if (queryFailure is not null)
            return queryFailure;

        var result = await groupService.GetGroupsAsync(
            caller.Value.AccountId,
            caller.Value.SessionId,
            cancellationToken);
        if (!result.IsSuccess)
            return MapFailure(result);

        var value = result.Value!;
        return Ok(new GroupListResponse(
            value.Items.Select(ToResponse).ToArray(),
            value.ActiveGroupId));
    }

    [HttpGet("{groupId}")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(GroupDetailResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetGroup(
        [FromRoute] string groupId,
        CancellationToken cancellationToken)
    {
        SetNoStore();
        var caller = await GetCallerAsync(cancellationToken);
        if (caller is null)
            return AuthenticationRequired();
        var queryFailure = RejectUnknownQuery();
        if (queryFailure is not null)
            return queryFailure;
        if (!TryParseGroupId(groupId, out var parsedGroupId))
            return InvalidId();

        var result = await groupService.GetGroupAsync(
            caller.Value.AccountId,
            caller.Value.SessionId,
            parsedGroupId,
            cancellationToken);
        return result.IsSuccess
            ? Ok(ToResponse(result.Value!))
            : MapFailure(result);
    }

    [HttpPut("{groupId}/budget")]
    [Consumes("application/json")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(GroupDetailResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateGroupTotal(
        [FromRoute] string groupId,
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
        if (!TryParseGroupId(groupId, out var parsedGroupId))
            return InvalidId();
        if (!TryDeserializeBody(
                body,
                new HashSet<string>(["totalBudgetVnd", "expectedRevision"], StringComparer.Ordinal),
                out UpdateGroupTotalRequest? request,
                out var bodyFailure))
        {
            return bodyFailure!;
        }

        if (!TryReadMutationContext(
                $"PUT:/groups/{parsedGroupId:D}/budget",
                new
                {
                    totalBudgetVnd = request!.TotalBudgetVnd,
                    expectedRevision = request.ExpectedRevision
                },
                out var mutation,
                out var keyFailure))
        {
            return keyFailure!;
        }

        var result = await groupService.UpdateGroupTotalAsync(
            caller.Value.AccountId,
            caller.Value.SessionId,
            parsedGroupId,
            request.TotalBudgetVnd,
            request.ExpectedRevision,
            mutation!,
            cancellationToken);
        return result.IsSuccess
            ? Ok(ToResponse(result.Value!))
            : MapFailure(result);
    }

    [HttpPut("{groupId}/members/me/cap")]
    [Consumes("application/json")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(GroupDetailResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateOwnCap(
        [FromRoute] string groupId,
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
        if (!TryParseGroupId(groupId, out var parsedGroupId))
            return InvalidId();
        if (!TryDeserializeBody(
                body,
                new HashSet<string>(["capVnd", "expectedRevision"], StringComparer.Ordinal),
                out UpdateOwnCapRequest? request,
                out var bodyFailure))
        {
            return bodyFailure!;
        }

        if (!TryReadMutationContext(
                $"PUT:/groups/{parsedGroupId:D}/members/me/cap",
                new
                {
                    capVnd = request!.CapVnd,
                    expectedRevision = request.ExpectedRevision
                },
                out var mutation,
                out var keyFailure))
        {
            return keyFailure!;
        }

        var result = await groupService.UpdateOwnCapAsync(
            caller.Value.AccountId,
            caller.Value.SessionId,
            parsedGroupId,
            request.CapVnd,
            request.ExpectedRevision,
            mutation!,
            cancellationToken);
        return result.IsSuccess
            ? Ok(ToResponse(result.Value!))
            : MapFailure(result);
    }

    [HttpPost("{groupId}/invitations")]
    [Consumes("application/json")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(InvitationCreatedResponse), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateOrRotateInvitation(
        [FromRoute] string groupId,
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
        if (!TryParseGroupId(groupId, out var parsedGroupId))
            return InvalidId();
        if (!TryDeserializeBody(
                body,
                new HashSet<string>(StringComparer.Ordinal),
                out EmptyRequest? request,
                out var bodyFailure))
        {
            return bodyFailure!;
        }

        if (!TryReadMutationContext(
                $"POST:/groups/{parsedGroupId:D}/invitations",
                new { },
                out var mutation,
                out var keyFailure))
        {
            return keyFailure!;
        }

        _ = request;
        var result = await groupService.CreateOrRotateInvitationAsync(
            caller.Value.AccountId,
            caller.Value.SessionId,
            parsedGroupId,
            mutation!,
            cancellationToken);
        if (!result.IsSuccess)
            return MapFailure(result);

        var value = result.Value!;
        return StatusCode(
            result.StatusCode,
            new InvitationCreatedResponse(
                value.InvitationId,
                value.InvitationUrl,
                value.ExpiresAt));
    }

    [HttpDelete("{groupId}/invitations/current")]
    [Produces("application/problem+json")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> RevokeInvitation(
        [FromRoute] string groupId,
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
        var bodyFailure = RejectUnexpectedBody();
        if (bodyFailure is not null)
            return bodyFailure;
        if (!TryParseGroupId(groupId, out var parsedGroupId))
            return InvalidId();

        if (!TryReadMutationContext(
                $"DELETE:/groups/{parsedGroupId:D}/invitations/current",
                new { },
                out var mutation,
                out var keyFailure))
        {
            return keyFailure!;
        }

        var result = await groupService.RevokeInvitationAsync(
            caller.Value.AccountId,
            caller.Value.SessionId,
            parsedGroupId,
            mutation!,
            cancellationToken);
        return result.IsSuccess
            ? NoContent()
            : MapFailure(result);
    }

    private IActionResult AuthenticationRequired()
        => CreateProblem(
            StatusCodes.Status401Unauthorized,
            "authentication-required",
            "A valid enabled session is required.");

    private IActionResult InvalidId()
        => CreateProblem(
            StatusCodes.Status400BadRequest,
            "invalid-id",
            "The group ID must be a UUID.");

    private static bool TryParseGroupId(string value, out Guid groupId)
        => Guid.TryParseExact(value, "D", out groupId);

    private static GroupSummaryResponse ToResponse(GroupSummaryDto value)
        => new(
            value.GroupId,
            value.Name,
            value.Role,
            value.TotalBudgetVnd,
            value.CurrentMemberCapVnd,
            value.Revision,
            value.MemberCount,
            value.BudgetReady,
            value.IsActive);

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

    private sealed record EmptyRequest;
}
