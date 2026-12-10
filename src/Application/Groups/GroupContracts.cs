namespace AITravelPlanner.Application.Groups;

public sealed record GroupSummaryDto(
    Guid GroupId,
    string Name,
    string Role,
    long? TotalBudgetVnd,
    long? CurrentMemberCapVnd,
    long Revision,
    int MemberCount,
    bool BudgetReady,
    bool IsActive);

public sealed record GroupListDto(
    IReadOnlyList<GroupSummaryDto> Items,
    Guid? ActiveGroupId);

public sealed record GroupMemberDto(
    string DisplayName,
    string Role,
    long? CapVnd,
    bool IsCurrentMember);

public sealed record GroupDetailDto(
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
    IReadOnlyList<GroupMemberDto> Members);

public sealed record InvitationPreviewDto(
    string GroupName,
    int MemberCount,
    int MaxMembers,
    DateTimeOffset ExpiresAt,
    bool JoinAvailable);

public sealed record InvitationCreatedDto(
    Guid InvitationId,
    string InvitationUrl,
    DateTimeOffset ExpiresAt);

public sealed record GroupValidationError(string Pointer, string Detail);

public sealed record GroupOperationResult<T>(
    T? Value,
    int StatusCode,
    string? Code,
    string? Detail,
    long? CurrentRevision = null,
    IReadOnlyList<GroupValidationError>? Errors = null)
{
    public bool IsSuccess => Code is null;

    public static GroupOperationResult<T> Success(T value, int statusCode = 200)
        => new(value, statusCode, null, null);

    public static GroupOperationResult<T> Failure(
        int statusCode,
        string code,
        string detail,
        long? currentRevision = null,
        IReadOnlyList<GroupValidationError>? errors = null)
        => new(default, statusCode, code, detail, currentRevision, errors);
}

public sealed record GroupMutationContext(
    Guid IdempotencyKey,
    string OperationScope,
    byte[] RequestFingerprint);
