using AITravelPlanner.Application.Me;
using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AITravelPlanner.Infrastructure.Social;

public sealed class Promotions(AppDbContext db, TimeProvider clock) : IPromotions
{
    public async Task<(PromotionResponse? Promotion, int FailureStatus)> CreateAsync(Guid accountId, CreatePromotionRequest request, CancellationToken cancellationToken)
    {
        var title = request.Title?.Trim();
        var text = request.Text?.Trim();
        if (string.IsNullOrWhiteSpace(title) || title.Length > 120 || string.IsNullOrWhiteSpace(text) || text.Length > 2000)
            return (null, 422);
        Guid? placeId = null;
        if (request.PlaceId is not null)
        {
            var place = await db.Places.AsNoTracking().Where(p => p.SourcePlaceId == request.PlaceId && p.PublicationState == "published").Select(p => p.Id).SingleOrDefaultAsync(cancellationToken);
            if (place == Guid.Empty) return (null, 404);
            placeId = place;
        }
        var now = clock.GetUtcNow();
        var pending = await db.Posts.CountAsync(p => p.AccountId == accountId && p.Kind == "promotion" && p.ModerationStatus == "pending" && p.WithdrawnAt == null, cancellationToken);
        if (pending >= 5) return (null, 422);
        var recent = await db.Posts.CountAsync(p => p.AccountId == accountId && p.Kind == "promotion" && p.CreatedAt >= now.AddHours(-24), cancellationToken);
        if (recent >= 5) return (null, 429);
        var post = new Post { PostId = Guid.NewGuid(), Kind = "promotion", AccountId = accountId, PlaceId = placeId, Title = title, Text = text, ModerationStatus = "pending", CreatedAt = now };
        db.Posts.Add(post);
        await db.SaveChangesAsync(cancellationToken);
        return (Map(post, request.PlaceId), 0);
    }

    public async Task<PromotionResponse?> GetAsync(Guid accountId, Guid postId, bool administrator, CancellationToken cancellationToken)
        => await db.Posts.AsNoTracking().Where(p => p.PostId == postId && p.Kind == "promotion" && (administrator || p.AccountId == accountId)).Select(p => new PromotionResponse(p.PostId.ToString("N"), p.Kind, p.Title!, p.Text, p.Place == null ? null : p.Place.SourcePlaceId, p.ModerationStatus!, p.CreatedAt, p.WithdrawnAt)).SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<PromotionResponse>> ListMineAsync(Guid accountId, string? status, int limit, CancellationToken cancellationToken)
        => await db.Posts.AsNoTracking()
            .Where(p => p.AccountId == accountId && p.Kind == "promotion" && (status == null || p.ModerationStatus == status))
            .OrderByDescending(p => p.CreatedAt)
            .ThenBy(p => p.PostId)
            .Take(limit)
            .Select(p => new PromotionResponse(p.PostId.ToString("N"), p.Kind, p.Title!, p.Text, p.Place == null ? null : p.Place.SourcePlaceId, p.ModerationStatus!, p.CreatedAt, p.WithdrawnAt))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<PromotionResponse>> ListAsync(string? status, int limit, CancellationToken cancellationToken)
        => await db.Posts.AsNoTracking().Where(p => p.Kind == "promotion" && (status == null || p.ModerationStatus == status)).OrderBy(p => p.CreatedAt).Take(limit).Select(p => new PromotionResponse(p.PostId.ToString("N"), p.Kind, p.Title!, p.Text, p.Place == null ? null : p.Place.SourcePlaceId, p.ModerationStatus!, p.CreatedAt, p.WithdrawnAt)).ToListAsync(cancellationToken);

    public async Task<(PromotionResponse? Promotion, int FailureStatus)> DecideAsync(Guid adminAccountId, Guid postId, PromotionDecisionRequest request, CancellationToken cancellationToken)
    {
        var decision = request.Decision?.Trim().ToLowerInvariant();
        var reason = request.Reason?.Trim();
        if (decision is not ("approved" or "rejected") || (decision == "rejected" && (string.IsNullOrWhiteSpace(reason) || reason.Length > 500))) return (null, 400);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var post = await db.Posts.Include(p => p.Place).SingleOrDefaultAsync(p => p.PostId == postId && p.Kind == "promotion" && p.WithdrawnAt == null, cancellationToken);
        if (post is null) return (null, 404);
        if (post.ModerationStatus != "pending") return (post.ModerationStatus == decision ? (Map(post, post.Place?.SourcePlaceId), 0) : (null, 409));
        post.ModerationStatus = decision;
        db.PromotionDecisions.Add(new PromotionDecision { PostId = postId, AdminAccountId = adminAccountId, Decision = decision, Reason = decision == "rejected" ? reason : null, DecidedAt = clock.GetUtcNow() });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (Map(post, post.Place?.SourcePlaceId), 0);
    }

    public async Task<int> WithdrawAsync(Guid accountId, Guid postId, CancellationToken cancellationToken)
    {
        var post = await db.Posts.SingleOrDefaultAsync(p => p.PostId == postId && p.Kind == "promotion" && p.AccountId == accountId, cancellationToken);
        if (post is null) return 404;
        post.WithdrawnAt ??= clock.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        return 0;
    }

    private static PromotionResponse Map(Post post, string? sourcePlaceId) => new(post.PostId.ToString("N"), post.Kind, post.Title!, post.Text, sourcePlaceId, post.ModerationStatus!, post.CreatedAt, post.WithdrawnAt);
}
