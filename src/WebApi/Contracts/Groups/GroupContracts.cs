namespace AITravelPlanner.WebApi.Contracts.Groups;

/// <summary>Creates a group with its initial group-wide VND budget.</summary>
public sealed record CreateGroupRequest
{
    public required string? Name { get; init; }
    public required long TotalBudgetVnd { get; init; }
}

/// <summary>Updates the group-wide VND budget at an expected revision.</summary>
public sealed record UpdateGroupTotalRequest
{
    public required long TotalBudgetVnd { get; init; }
    public required long ExpectedRevision { get; init; }
}

/// <summary>Updates the authenticated member's own VND cap.</summary>
public sealed record UpdateOwnCapRequest
{
    public required long? CapVnd { get; init; }
    public required long ExpectedRevision { get; init; }
}

/// <summary>Contains an invitation token for preview or explicit acceptance.</summary>
public sealed record InvitationTokenRequest
{
    public required string? Token { get; init; }
}

/// <summary>Selects a group for the authenticated session, or clears selection.</summary>
public sealed record SetActiveGroupRequest
{
    public required Guid? GroupId { get; init; }
}

/// <summary>A group summary visible to one of its current members.</summary>
public sealed record GroupSummaryResponse(
    Guid GroupId,
    string Name,
    string Role,
    long? TotalBudgetVnd,
    long? CurrentMemberCapVnd,
    long Revision,
    int MemberCount,
    bool BudgetReady,
    bool IsActive);

/// <summary>A member-safe detail view of a group and its current budgets.</summary>
public sealed record GroupDetailResponse(
    Guid GroupId,
    string Name,
    string Role,
    long? TotalBudgetVnd,
    long? CurrentMemberCapVnd,
    long Revision,
    int MemberCount,
    bool BudgetReady,
    DateTimeOffset CreatedAt,
    long? LowestMemberCapVnd,
    IReadOnlyList<GroupMemberResponse> Members);

/// <summary>Displays only the public group role, display name, and cap.</summary>
public sealed record GroupMemberResponse(
    string DisplayName,
    string Role,
    long? CapVnd,
    bool IsCurrentMember);

/// <summary>Lists the caller's groups and the current session's active selection.</summary>
public sealed record GroupListResponse(
    IReadOnlyList<GroupSummaryResponse> Items,
    Guid? ActiveGroupId);

/// <summary>Read-only information shown before an invitation is accepted.</summary>
public sealed record InvitationPreviewResponse(
    string GroupName,
    int MemberCount,
    int MaxMembers,
    DateTimeOffset ExpiresAt,
    bool JoinAvailable);

/// <summary>An invitation URL returned only to an authorized group creator.</summary>
public sealed record InvitationCreatedResponse(
    Guid InvitationId,
    string InvitationUrl,
    DateTimeOffset ExpiresAt);

/// <summary>The active group selected for one authenticated session.</summary>
public sealed record ActiveGroupResponse(Guid? GroupId);
