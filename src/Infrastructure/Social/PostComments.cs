using System.Globalization;
using System.Text;
using AITravelPlanner.Application.Me;
using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AITravelPlanner.Infrastructure.Social;

public sealed class PostComments(AppDbContext db, ISafetyService safety, TimeProvider clock) : IPostComments
{
    public const int MaxCommentsPerMinute = 30;
    public const int MaxCommentLength = 1000;

    public static bool IsCommentable(Post post)
        => post.DeletedAt == null
            && post.WithdrawnAt == null
            && (post.Kind == "moment" || (post.Kind == "promotion" && post.ModerationStatus == "approved"));

    public async Task<(CommentPageResponse? Page, int FailureStatus)> ListAsync(
        Guid accountId,
        Guid postId,
        string? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        if (limit is < 1 or > 50)
            return (null, 400);

        DateTimeOffset? cursorCreatedAt = null;
        Guid cursorCommentId = Guid.Empty;
        if (!string.IsNullOrEmpty(cursor))
        {
            if (!TryDecodeCursor(cursor, out var parsedCreatedAt, out cursorCommentId))
                return (null, 400);
            cursorCreatedAt = parsedCreatedAt;
        }

        var canComment = await PostIsCommentableForViewerAsync(accountId, postId, cancellationToken);
        if (!canComment)
            return (null, 404);

        var blockedPeers = await safety.GetBlockedPeerIdsAsync(accountId, cancellationToken);

        var query = db.PostComments.AsNoTracking()
            .Where(comment => comment.PostId == postId
                && comment.DeletedAt == null
                && !blockedPeers.Contains(comment.AccountId));

        if (cursorCreatedAt is not null)
        {
            var boundaryTime = cursorCreatedAt.Value;
            var boundaryId = cursorCommentId;
            query = query.Where(comment =>
                comment.CreatedAt > boundaryTime
                || (comment.CreatedAt == boundaryTime && comment.CommentId.CompareTo(boundaryId) > 0));
        }

        var rows = await query
            .OrderBy(comment => comment.CreatedAt)
            .ThenBy(comment => comment.CommentId)
            .Take(limit + 1)
            .Select(comment => new
            {
                comment.CommentId,
                comment.AccountId,
                DisplayName = comment.Author.DisplayName,
                comment.Text,
                comment.CreatedAt
            })
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > limit;
        if (hasMore)
            rows.RemoveAt(rows.Count - 1);

        var items = rows
            .Select(row => new CommentResponse(
                row.CommentId.ToString("N"),
                string.IsNullOrWhiteSpace(row.DisplayName) ? "Member" : row.DisplayName,
                row.Text,
                row.CreatedAt,
                row.AccountId == accountId,
                row.AccountId == accountId ? null : row.AccountId.ToString("N")))
            .ToList();

        var nextCursor = hasMore && rows.Count > 0
            ? EncodeCursor(rows[^1].CreatedAt, rows[^1].CommentId)
            : null;

        return (new CommentPageResponse(items, nextCursor), 0);
    }

    public async Task<(CommentResponse? Comment, int FailureStatus)> CreateAsync(
        Guid accountId,
        Guid postId,
        string text,
        CancellationToken cancellationToken)
    {
        var trimmed = text.Trim();
        var runeCount = trimmed.EnumerateRunes().Count();
        if (runeCount is < 1 or > MaxCommentLength)
            return (null, 422);

        var canComment = await PostIsCommentableForViewerAsync(accountId, postId, cancellationToken);
        if (!canComment)
            return (null, 404);

        var now = clock.GetUtcNow();
        var windowStart = now.AddMinutes(-1);
        var recentCount = await db.PostComments.CountAsync(
            comment => comment.AccountId == accountId && comment.CreatedAt >= windowStart,
            cancellationToken);
        if (recentCount >= MaxCommentsPerMinute)
            return (null, 429);

        var displayName = await db.Users.AsNoTracking()
            .Where(user => user.Id == accountId)
            .Select(user => user.DisplayName)
            .SingleOrDefaultAsync(cancellationToken);

        var entity = new PostComment
        {
            CommentId = Guid.NewGuid(),
            PostId = postId,
            AccountId = accountId,
            Text = trimmed,
            CreatedAt = now
        };
        db.PostComments.Add(entity);
        await db.SaveChangesAsync(cancellationToken);

        return (new CommentResponse(
            entity.CommentId.ToString("N"),
            string.IsNullOrWhiteSpace(displayName) ? "Member" : displayName,
            entity.Text,
            entity.CreatedAt,
            CanDelete: true,
            AuthorMemberId: null), 0);
    }

    public async Task<int> DeleteAsync(
        Guid accountId,
        Guid commentId,
        CancellationToken cancellationToken)
    {
        var comment = await db.PostComments
            .Include(candidate => candidate.Post)
            .SingleOrDefaultAsync(candidate => candidate.CommentId == commentId, cancellationToken);

        if (comment is null || comment.DeletedAt != null || !IsCommentable(comment.Post))
            return 404;

        if (comment.Post.Kind == "moment"
            && await safety.IsMutuallyBlockedAsync(accountId, comment.Post.AccountId, cancellationToken))
            return 404;

        if (comment.AccountId != accountId)
            return 403;

        comment.DeletedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        return 0;
    }

    private async Task<bool> PostIsCommentableForViewerAsync(Guid viewerAccountId, Guid postId, CancellationToken cancellationToken)
    {
        var post = await db.Posts.AsNoTracking()
            .Where(p => p.PostId == postId)
            .Select(p => new { p.Kind, p.AccountId, p.ModerationStatus, p.DeletedAt, p.WithdrawnAt })
            .SingleOrDefaultAsync(cancellationToken);

        if (post is null || post.DeletedAt != null || post.WithdrawnAt != null)
            return false;

        if (post.Kind == "promotion")
            return post.ModerationStatus == "approved";

        if (post.Kind != "moment")
            return false;

        return !await safety.IsMutuallyBlockedAsync(viewerAccountId, post.AccountId, cancellationToken);
    }

    private static string EncodeCursor(DateTimeOffset createdAt, Guid commentId)
    {
        var payload = $"{createdAt.UtcTicks.ToString(CultureInfo.InvariantCulture)}:{commentId:N}";
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(payload))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    private static bool TryDecodeCursor(string cursor, out DateTimeOffset createdAt, out Guid commentId)
    {
        createdAt = default;
        commentId = Guid.Empty;
        try
        {
            var normalized = cursor.Replace('-', '+').Replace('_', '/');
            var padding = (4 - (normalized.Length % 4)) % 4;
            if (padding > 0) normalized = normalized.PadRight(normalized.Length + padding, '=');
            var payload = Encoding.UTF8.GetString(Convert.FromBase64String(normalized));
            var parts = payload.Split(':');
            if (parts.Length != 2) return false;
            if (!long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)) return false;
            if (!Guid.TryParseExact(parts[1], "N", out commentId)) return false;
            createdAt = new DateTimeOffset(ticks, TimeSpan.Zero);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
