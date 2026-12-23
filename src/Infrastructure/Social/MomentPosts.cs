using AITravelPlanner.Application.Me;
using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AITravelPlanner.Infrastructure.Social;

public sealed class MomentPosts(AppDbContext db, TimeProvider clock) : IMomentPosts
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
        return (new MomentResponse(post.PostId.ToString("N"), post.Kind, null, post.Text, placeId, post.CreatedAt), false);
    }

    public async Task<IReadOnlyList<MomentResponse>> ListAsync(CancellationToken cancellationToken)
        => await db.Posts.AsNoTracking()
            .Where(post => post.DeletedAt == null
                && post.WithdrawnAt == null
                && (post.Kind == "moment" || post.ModerationStatus == "approved"))
            .OrderByDescending(post => post.CreatedAt)
            .ThenBy(post => post.PostId)
            .Take(50)
            .Select(post => new MomentResponse(
                post.PostId.ToString("N"), post.Kind, post.Title, post.Text,
                post.Place == null ? null : post.Place.SourcePlaceId, post.CreatedAt))
            .ToListAsync(cancellationToken);
}
