using AITravelPlanner.Application.Abstractions.Repositories;
using AITravelPlanner.Application.DTOs;
using Application.Shared;
using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Infrastructure.Persistence.Repositories;

public sealed class PlaceRepository(AppDbContext dbContext) : IPlaceRepository
{
    private static readonly TimeZoneInfo HoChiMinhTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");

    public async Task<CheckInWriteResult> CreateCheckInAsync(
        Guid accountId,
        string placeId,
        CancellationToken cancellationToken)
    {
        var place = await GetEligiblePlaceAsync(placeId, cancellationToken);
        if (place is null)
            return new CheckInWriteResult(CheckInWriteStatus.PlaceNotFound, null);

        var now = DateTimeOffset.UtcNow;
        var localDate = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTime(now, HoChiMinhTimeZone).DateTime);
        var existing = await GetCheckInAsync(accountId, place.Id, localDate, cancellationToken);
        if (existing is not null)
            return new CheckInWriteResult(CheckInWriteStatus.AlreadyExists, ToCheckInDto(existing));

        var checkIn = new CheckIn
        {
            AccountId = accountId,
            PlaceId = place.Id,
            CheckedInAt = now,
            LocalDate = localDate
        };
        dbContext.CheckIns.Add(checkIn);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            dbContext.Entry(checkIn).State = EntityState.Detached;
            existing = await GetCheckInAsync(accountId, place.Id, localDate, cancellationToken);
            if (existing is null)
                throw;

            return new CheckInWriteResult(CheckInWriteStatus.AlreadyExists, ToCheckInDto(existing));
        }

        return new CheckInWriteResult(
            CheckInWriteStatus.Created,
            ToCheckInDto(checkIn, place.SourcePlaceId));
    }

    public Task<PagedList<VisitedPlaceDto>> GetVisitedPlacesAsync(
        Guid accountId,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var visits = dbContext.CheckIns
            .AsNoTracking()
            .Where(checkIn =>
                checkIn.AccountId == accountId
                && checkIn.Place.DeletedAt == null
                && checkIn.Place.PublicationState == "published"
                && !checkIn.Place.PlanningRestricted)
            .GroupBy(checkIn => new
            {
                DatabasePlaceId = checkIn.PlaceId,
                checkIn.Place.SourcePlaceId,
                checkIn.Place.Name,
                District = checkIn.Place.DistrictName,
                Category = checkIn.Place.CategoryCode,
                checkIn.Place.Latitude,
                checkIn.Place.Longitude
            })
            .Select(group => new
            {
                group.Key.DatabasePlaceId,
                group.Key.SourcePlaceId,
                group.Key.Name,
                group.Key.District,
                group.Key.Category,
                group.Key.Latitude,
                group.Key.Longitude,
                FirstCheckedInAt = group.Min(checkIn => checkIn.CheckedInAt),
                LastCheckedInAt = group.Max(checkIn => checkIn.CheckedInAt)
            });

        var memberReviews = dbContext.Reviews
            .AsNoTracking()
            .Where(review => review.AccountId == accountId);
        var query =
            from visit in visits
            join review in memberReviews
                on visit.DatabasePlaceId equals review.PlaceId into reviewMatches
            from review in reviewMatches.DefaultIfEmpty()
            orderby visit.LastCheckedInAt descending, visit.SourcePlaceId
            select new VisitedPlaceDto(
                visit.SourcePlaceId,
                visit.Name,
                visit.District,
                visit.Category,
                visit.Latitude,
                visit.Longitude,
                visit.FirstCheckedInAt,
                visit.LastCheckedInAt,
                review == null
                    ? null
                    : new VisitedPlaceReviewDto(
                        review.Rating,
                        review.UpdatedAt ?? review.CreatedAt));

        return PagedList<VisitedPlaceDto>.CreateAsync(
            query,
            pageNumber,
            pageSize,
            cancellationToken);
    }

    public async Task<ReviewWriteResult> UpsertReviewAsync(
        Guid accountId,
        string placeId,
        short rating,
        CancellationToken cancellationToken)
    {
        await using (var transaction = await dbContext.Database
            .BeginTransactionAsync(cancellationToken))
        {
            var place = await GetEligiblePlaceAsync(placeId, cancellationToken);
            if (place is null)
                return new ReviewWriteResult(ReviewWriteStatus.PlaceNotFound, null);

            if (!await HasCheckInAsync(accountId, place.Id, cancellationToken))
                return new ReviewWriteResult(ReviewWriteStatus.CheckInRequired, null);

            var existing = await GetReviewForUpdateAsync(accountId, place.Id, cancellationToken);
            if (existing is not null)
            {
                if (existing.Rating != rating)
                {
                    existing.Rating = rating;
                    existing.Revision++;
                    await dbContext.SaveChangesAsync(cancellationToken);
                }

                await transaction.CommitAsync(cancellationToken);
                return new ReviewWriteResult(
                    ReviewWriteStatus.Existing,
                    ToReviewDto(existing, place.SourcePlaceId));
            }

            var review = new Review
            {
                AccountId = accountId,
                PlaceId = place.Id,
                Rating = rating,
                Revision = 1
            };
            dbContext.Reviews.Add(review);

            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return new ReviewWriteResult(
                    ReviewWriteStatus.Created,
                    ToReviewDto(review, place.SourcePlaceId));
            }
            catch (DbUpdateException exception) when (IsUniqueViolation(exception))
            {
                dbContext.Entry(review).State = EntityState.Detached;
                await transaction.RollbackAsync(cancellationToken);
            }
        }

        return await ResolveConcurrentReviewAsync(
            accountId,
            placeId,
            rating,
            cancellationToken);
    }

    private Task<Place?> GetEligiblePlaceAsync(
        string placeId,
        CancellationToken cancellationToken)
        => dbContext.Places
            .AsNoTracking()
            .SingleOrDefaultAsync(place =>
                place.SourcePlaceId == placeId
                && place.DeletedAt == null
                && place.PublicationState == "published"
                && !place.PlanningRestricted,
                cancellationToken);

    private Task<CheckIn?> GetCheckInAsync(
        Guid accountId,
        Guid placeId,
        DateOnly localDate,
        CancellationToken cancellationToken)
        => dbContext.CheckIns
            .AsNoTracking()
            .Include(checkIn => checkIn.Place)
            .SingleOrDefaultAsync(checkIn =>
                checkIn.AccountId == accountId
                && checkIn.PlaceId == placeId
                && checkIn.LocalDate == localDate,
                cancellationToken);

    private Task<bool> HasCheckInAsync(
        Guid accountId,
        Guid placeId,
        CancellationToken cancellationToken)
        => dbContext.CheckIns
            .AnyAsync(checkIn =>
                checkIn.AccountId == accountId
                && checkIn.PlaceId == placeId,
                cancellationToken);

    private async Task<Review?> GetReviewForUpdateAsync(
        Guid accountId,
        Guid placeId,
        CancellationToken cancellationToken)
    {
        var reviews = await dbContext.Reviews
            .FromSqlInterpolated(
                $"SELECT * FROM reviews WHERE account_id = {accountId} AND place_id = {placeId} FOR UPDATE")
            .ToListAsync(cancellationToken);
        return reviews.SingleOrDefault();
    }

    private async Task<ReviewWriteResult> ResolveConcurrentReviewAsync(
        Guid accountId,
        string placeId,
        short rating,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database
            .BeginTransactionAsync(cancellationToken);

        var place = await GetEligiblePlaceAsync(placeId, cancellationToken);
        if (place is null)
            return new ReviewWriteResult(ReviewWriteStatus.PlaceNotFound, null);

        if (!await HasCheckInAsync(accountId, place.Id, cancellationToken))
            return new ReviewWriteResult(ReviewWriteStatus.CheckInRequired, null);

        var existing = await GetReviewForUpdateAsync(accountId, place.Id, cancellationToken)
            ?? throw new InvalidOperationException(
                "A conflicting review was not available after the unique constraint violation.");

        if (existing.Rating != rating)
        {
            existing.Rating = rating;
            existing.Revision++;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return new ReviewWriteResult(
            ReviewWriteStatus.Existing,
            ToReviewDto(existing, place.SourcePlaceId));
    }

    private static bool IsUniqueViolation(DbUpdateException exception)
        => exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation
        };

    private static CheckInDto ToCheckInDto(CheckIn checkIn)
        => ToCheckInDto(checkIn, checkIn.Place.SourcePlaceId);

    private static CheckInDto ToCheckInDto(CheckIn checkIn, string sourcePlaceId)
        => new(checkIn.Id.ToString("D"), sourcePlaceId, checkIn.CheckedInAt);

    private static ReviewDto ToReviewDto(Review review, string sourcePlaceId)
        => new(
            sourcePlaceId,
            review.Rating,
            review.CreatedAt,
            review.UpdatedAt ?? review.CreatedAt);
}
