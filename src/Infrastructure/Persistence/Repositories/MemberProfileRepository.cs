using System.Text.Json;
using AITravelPlanner.Application.Abstractions.Repositories;
using AITravelPlanner.Application.DTOs;
using AITravelPlanner.Application.Me;
using Application.Shared;
using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Infrastructure.Persistence.Repositories;

public sealed class MemberProfileRepository(AppDbContext dbContext) : IMemberProfileRepository
{
    public async Task<MemberProfileDto?> GetProfileAsync(
        Guid accountId,
        CancellationToken cancellationToken)
    {
        var user = await dbContext.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(user => user.Id == accountId, cancellationToken);
        return user is null ? null : ToProfile(user);
    }

    public async Task<MemberProfileDto?> ReplaceInterestsAsync(
        Guid accountId,
        IReadOnlyList<string> interests,
        CancellationToken cancellationToken)
    {
        var user = await dbContext.Users
            .SingleOrDefaultAsync(user => user.Id == accountId, cancellationToken);
        if (user is null)
            return null;

        user.Interests = JsonSerializer.SerializeToElement(interests);
        await dbContext.SaveChangesAsync(cancellationToken);
        return ToProfile(user);
    }

    public async Task<AddWantToGoResult> AddWantToGoAsync(
        Guid accountId,
        string placeId,
        CancellationToken cancellationToken)
    {
        var place = await GetEligiblePlaceAsync(placeId, cancellationToken);
        if (place is null)
            return new AddWantToGoResult(AddWantToGoStatus.PlaceNotFound, null);

        var alreadyExists = await dbContext.WantToGo
            .AnyAsync(entry => entry.AccountId == accountId && entry.PlaceId == place.Id,
                cancellationToken);
        if (alreadyExists)
            return new AddWantToGoResult(AddWantToGoStatus.AlreadyExists, null);

        var entry = new WantToGo
        {
            AccountId = accountId,
            PlaceId = place.Id,
            Place = place
        };
        dbContext.WantToGo.Add(entry);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation
            })
        {
            return new AddWantToGoResult(AddWantToGoStatus.AlreadyExists, null);
        }

        return new AddWantToGoResult(
            AddWantToGoStatus.Created,
            ToWantToGoEntry(entry, place));
    }

    public Task<PagedList<WantToGoEntryDto>> GetWantToGoAsync(
        Guid accountId,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var entries = dbContext.WantToGo
            .AsNoTracking()
            .Where(entry => entry.AccountId == accountId
                && entry.Place.DeletedAt == null
                && entry.Place.PublicationState == "published"
                && !entry.Place.PlanningRestricted);

        return PagedList<WantToGoEntryDto>.CreateAsync(
            entries
            .OrderByDescending(entry => entry.SavedAt)
            .ThenBy(entry => entry.Place.SourcePlaceId)
            .Select(entry => new WantToGoEntryDto(
                entry.Place.SourcePlaceId,
                entry.Place.Name,
                entry.Place.DistrictName,
                entry.Place.CategoryCode,
                entry.SavedAt)),
            pageNumber,
            pageSize,
            cancellationToken);
    }

    public async Task<bool> RemoveWantToGoAsync(
        Guid accountId,
        string placeId,
        CancellationToken cancellationToken)
    {
        var entry = await dbContext.WantToGo
            .Include(item => item.Place)
            .SingleOrDefaultAsync(item =>
                item.AccountId == accountId
                && item.Place.SourcePlaceId == placeId
                && item.Place.DeletedAt == null
                && item.Place.PublicationState == "published"
                && !item.Place.PlanningRestricted,
                cancellationToken);
        if (entry is null)
            return false;

        dbContext.WantToGo.Remove(entry);
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    private Task<Place?> GetEligiblePlaceAsync(
        string placeId,
        CancellationToken cancellationToken)
        => dbContext.Places.SingleOrDefaultAsync(place =>
            place.SourcePlaceId == placeId
            && place.DeletedAt == null
            && place.PublicationState == "published"
            && !place.PlanningRestricted,
            cancellationToken);

    private static MemberProfileDto ToProfile(User user)
    {
        var interests = user.Interests.ValueKind == JsonValueKind.Array
            ? user.Interests.EnumerateArray()
                .Where(value => value.ValueKind == JsonValueKind.String)
                .Select(value => value.GetString()!)
                .ToArray()
            : Array.Empty<string>();

        return new MemberProfileDto(user.DisplayName, interests);
    }

    private static WantToGoEntryDto ToWantToGoEntry(WantToGo entry, Place place)
        => new(
            place.SourcePlaceId,
            place.Name,
            place.DistrictName,
            place.CategoryCode,
            entry.SavedAt);
}
