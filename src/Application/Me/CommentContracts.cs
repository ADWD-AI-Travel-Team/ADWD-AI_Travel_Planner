namespace AITravelPlanner.Application.Me;

public sealed record CreateCommentRequest(string? Text);

public sealed record CommentResponse(
    string CommentId,
    string AuthorDisplayName,
    string Text,
    DateTimeOffset CreatedAt,
    bool CanDelete = false,
    string? AuthorMemberId = null);

public sealed record CommentPageResponse(
    IReadOnlyList<CommentResponse> Items,
    string? NextCursor);

public interface IPostComments
{
    Task<(CommentPageResponse? Page, int FailureStatus)> ListAsync(
        Guid accountId,
        Guid postId,
        string? cursor,
        int limit,
        CancellationToken cancellationToken);

    Task<(CommentResponse? Comment, int FailureStatus)> CreateAsync(
        Guid accountId,
        Guid postId,
        string text,
        CancellationToken cancellationToken);

    Task<int> DeleteAsync(
        Guid accountId,
        Guid commentId,
        CancellationToken cancellationToken);
}
