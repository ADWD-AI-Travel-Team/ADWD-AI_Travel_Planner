using AITravelPlanner.Application.Me;
using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AITravelPlanner.Infrastructure.Social;

public sealed class MomentPosts(AppDbContext db, ISafetyService safety, TimeProvider clock) : IMomentPosts
{
    public async Task<(MomentResponse? Post, bool PlaceUnavailable)> CreateAsync(
        Guid accountId, string? text, string? placeId, CancellationToken cancellationToken)
    {
        Guid? catalogPlaceId = null;
        if (placeId is not null)
        {
            var place = await db.Places.AsNoTracking()
                .Where(candidate => candidate.SourcePlaceId == placeId && candidate.PublicationState == "published")
                .Select(candidate => new { candidate.Id })
                .SingleOrDefaultAsync(cancellationToken);
            if (place is null)
                return (null, true);
            catalogPlaceId = place.Id;
        }

        var displayName = await db.Users.AsNoTracking()
            .Where(u => u.Id == accountId)
            .Select(u => u.DisplayName)
            .SingleOrDefaultAsync(cancellationToken);

        var post = new Post
        {
            PostId = Guid.NewGuid(),
            Kind = "moment",
            AccountId = accountId,
            PlaceId = catalogPlaceId,
            Text = text!.Trim(),
            CreatedAt = clock.GetUtcNow()
        };
        db.Posts.Add(post);
        await db.SaveChangesAsync(cancellationToken);
        return (new MomentResponse(
            post.PostId.ToString("N"),
            post.Kind,
            null,
            post.Text,
            placeId,
            post.CreatedAt,
            IsPromotional: false,
            CommentCount: 0,
            AuthorMemberId: accountId.ToString("N"),
            AuthorDisplayName: string.IsNullOrWhiteSpace(displayName) ? "Member" : displayName,
            IsMine: true), false);
    }

    public async Task<IReadOnlyList<MomentResponse>> ListAsync(Guid viewerAccountId, CancellationToken cancellationToken)
    {
        var blockedPeers = await safety.GetBlockedPeerIdsAsync(viewerAccountId, cancellationToken);

        var rows = await db.Posts.AsNoTracking()
            .Where(post => post.DeletedAt == null
                && post.WithdrawnAt == null
                && (post.Kind == "moment" || post.ModerationStatus == "approved"))
            .OrderByDescending(post => post.CreatedAt)
            .ThenBy(post => post.PostId)
            .Take(50)
            .Select(post => new
            {
                post.PostId,
                post.Kind,
                post.AccountId,
                post.Title,
                post.Text,
                PlaceId = post.Place == null ? null : post.Place.SourcePlaceId,
                post.CreatedAt,
                CommentCount = post.Comments.Count(comment => comment.DeletedAt == null && !blockedPeers.Contains(comment.AccountId))
            })
            .ToListAsync(cancellationToken);

        // Mutual blocks hide member-authored moments, never approved business promotions.
        var visible = rows
            .Where(post => post.Kind == "promotion" || !blockedPeers.Contains(post.AccountId))
            .ToList();

        var momentAuthorIds = visible
            .Where(post => post.Kind == "moment")
            .Select(post => post.AccountId)
            .Distinct()
            .ToList();

        var authorNames = momentAuthorIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Users.AsNoTracking()
                .Where(u => momentAuthorIds.Contains(u.Id))
                .ToDictionaryAsync(
                    u => u.Id,
                    u => string.IsNullOrWhiteSpace(u.DisplayName) ? "Member" : u.DisplayName,
                    cancellationToken);

        return visible
            .Select(post => new MomentResponse(
                post.PostId.ToString("N"),
                post.Kind,
                post.Title,
                post.Text,
                post.PlaceId,
                post.CreatedAt,
                post.Kind == "promotion",
                post.CommentCount,
                post.Kind == "moment" ? post.AccountId.ToString("N") : null,
                post.Kind == "moment" ? authorNames.GetValueOrDefault(post.AccountId, "Member") : null,
                post.Kind == "moment" && post.AccountId == viewerAccountId))
            .ToList();
    }
}
