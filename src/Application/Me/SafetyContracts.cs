namespace AITravelPlanner.Application.Me;

public sealed record BlockedMemberResponse(
    string MemberId,
    string DisplayName,
    DateTimeOffset BlockedAt);

public sealed record BlockedMembersListResponse(
    IReadOnlyList<BlockedMemberResponse> Items);

public sealed record CreateReportRequest(
    string? TargetType,
    string? TargetId,
    string? Reason,
    string? Details);

public sealed record ReportCreatedResponse(
    string ReportId,
    string Status);

public sealed record MemberReportStatusResponse(
    string ReportId,
    string TargetType,
    string TargetId,
    string Reason,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ResolvedAt);

public sealed record AdminReportResponse(
    string ReportId,
    string ReporterAccountId,
    string ReporterDisplayName,
    string TargetType,
    string TargetId,
    string Reason,
    string? Details,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ResolvedAt,
    string? ResolutionDecision,
    string? ResolutionNote,
    DateTimeOffset? ResolutionAt);

public sealed record AdminReportQueueResponse(
    IReadOnlyList<AdminReportResponse> Items,
    string? NextCursor);

public sealed record ResolveReportRequest(
    string? Decision,
    string? InternalNote);

public interface ISafetyService
{
    Task<IReadOnlyList<BlockedMemberResponse>> ListBlocksAsync(
        Guid accountId,
        CancellationToken cancellationToken);

    Task<int> BlockMemberAsync(
        Guid accountId,
        Guid targetMemberId,
        CancellationToken cancellationToken);

    Task<int> UnblockMemberAsync(
        Guid accountId,
        Guid targetMemberId,
        CancellationToken cancellationToken);

    Task<bool> IsMutuallyBlockedAsync(
        Guid accountA,
        Guid accountB,
        CancellationToken cancellationToken);

    Task<HashSet<Guid>> GetBlockedPeerIdsAsync(
        Guid accountId,
        CancellationToken cancellationToken);

    Task<(ReportCreatedResponse? Created, string? DuplicateReportId, int FailureStatus)> CreateReportAsync(
        Guid reporterAccountId,
        CreateReportRequest request,
        CancellationToken cancellationToken);

    Task<MemberReportStatusResponse?> GetOwnReportAsync(
        Guid reporterAccountId,
        Guid reportId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<AdminReportResponse>> ListAdminReportsAsync(
        string? status,
        int limit,
        CancellationToken cancellationToken);

    Task<(AdminReportResponse? Report, int FailureStatus)> ResolveReportAsync(
        Guid adminAccountId,
        Guid reportId,
        ResolveReportRequest request,
        CancellationToken cancellationToken);
}
