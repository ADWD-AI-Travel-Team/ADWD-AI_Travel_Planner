namespace AITravelPlanner.Application.Me;

public sealed record CompanionDiscoverySettingResponse(bool OptedIn);

public sealed record UpdateCompanionDiscoveryRequest(bool? OptedIn);

public sealed record CompanionCardResponse(
    string MemberId,
    string DisplayName,
    IReadOnlyList<string> Interests,
    int MatchScore,
    string InterestStatus = "none");

public sealed record CompanionDiscoveryResponse(
    IReadOnlyList<CompanionCardResponse> Items,
    string? NextCursor);

public sealed record CompanionInterestResponse(
    string MemberId,
    string Status);

public sealed record CompanionGroupInviteItemResponse(
    string InviteId,
    string GroupId,
    string GroupName,
    string InvitationUrl,
    DateTimeOffset ExpiresAt,
    DateTimeOffset CreatedAt,
    bool SentByMe);

public sealed record CompanionMatchResponse(
    string MemberId,
    string DisplayName,
    IReadOnlyList<string> Interests,
    DateTimeOffset MatchedAt,
    IReadOnlyList<CompanionGroupInviteItemResponse> GroupInvitations);

public sealed record CompanionMatchesResponse(
    IReadOnlyList<CompanionMatchResponse> Items);

public sealed record SendCompanionGroupInviteRequest(string? GroupId);

public sealed record MatchScoreCandidate(
    int CandidateIndex,
    IReadOnlyList<string> RequesterInterests,
    IReadOnlyList<string> CandidateInterests);

public sealed record MatchScoreResult(
    int CandidateIndex,
    int MatchScore);

public interface ICompanionMatchScorer
{
    Task<IReadOnlyList<MatchScoreResult>?> ScoreAsync(
        IReadOnlyList<MatchScoreCandidate> candidates,
        CancellationToken cancellationToken);
}

public interface ICompanionService
{
    Task<CompanionDiscoverySettingResponse> GetDiscoverySettingAsync(
        Guid accountId,
        CancellationToken cancellationToken);

    Task<CompanionDiscoverySettingResponse> SetDiscoverySettingAsync(
        Guid accountId,
        bool optedIn,
        CancellationToken cancellationToken);

    Task<(CompanionDiscoveryResponse? Response, int FailureStatus)> DiscoverAsync(
        Guid accountId,
        int limit,
        CancellationToken cancellationToken);

    Task<(CompanionInterestResponse? Response, int FailureStatus)> ExpressInterestAsync(
        Guid accountId,
        Guid targetMemberId,
        CancellationToken cancellationToken);

    Task<int> WithdrawInterestAsync(
        Guid accountId,
        Guid targetMemberId,
        CancellationToken cancellationToken);

    Task<(CompanionMatchesResponse? Response, int FailureStatus)> ListMatchesAsync(
        Guid accountId,
        CancellationToken cancellationToken);

    Task<(CompanionGroupInviteItemResponse? Invite, int FailureStatus, string? ErrorDetail)> SendGroupInvitationAsync(
        Guid accountId,
        Guid sessionId,
        Guid targetMemberId,
        Guid groupId,
        Guid idempotencyKey,
        CancellationToken cancellationToken);
}
