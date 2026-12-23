namespace AITravelPlanner.Application.Me;

public sealed record CreateMomentRequest(string? Text, string? PlaceId);
public sealed record MomentResponse(
    string PostId,
    string Kind,
    string? Title,
    string Text,
    string? PlaceId,
    DateTimeOffset CreatedAt,
    bool IsPromotional = false,
    int CommentCount = 0,
    string? AuthorMemberId = null,
    string? AuthorDisplayName = null,
    bool IsMine = false);
public sealed record MomentFeedResponse(IReadOnlyList<MomentResponse> Items);

public interface IMomentPosts
{
    Task<(MomentResponse? Post, bool PlaceUnavailable)> CreateAsync(
        Guid accountId, string? text, string? placeId, CancellationToken cancellationToken);
    Task<IReadOnlyList<MomentResponse>> ListAsync(Guid viewerAccountId, CancellationToken cancellationToken);
}
