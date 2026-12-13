using System.Data.Common;
using System.Text.Json;
using AITravelPlanner.Application.Places;
using AITravelPlanner.Domain.Places;
using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace AITravelPlanner.Infrastructure.Places;

public sealed class EfPlaceCatalog(AppDbContext dbContext) : IPlaceCatalog
{
    private static readonly string[] DayNames =
        ["mon", "tue", "wed", "thu", "fri", "sat", "sun"];

    public async ValueTask<IReadOnlyList<PlaceCatalogRecord>> ReadAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            if (dbContext.Database.CurrentTransaction is { } currentTransaction)
            {
                if (currentTransaction.GetDbTransaction().IsolationLevel is not
                    (System.Data.IsolationLevel.RepeatableRead or System.Data.IsolationLevel.Serializable))
                {
                    throw new InvalidOperationException("A consistent transaction is required for catalog reads.");
                }
                return await ReadWithinTransactionAsync(cancellationToken);
            }

            await using var transaction = await dbContext.Database.BeginTransactionAsync(
                System.Data.IsolationLevel.RepeatableRead, cancellationToken);
            var places = await ReadWithinTransactionAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return places;
        }

        catch (DbException exception)
        {
            throw new PlaceCatalogUnavailableException("The place catalog could not be read.", exception);
        }
        catch (TimeoutException exception)
        {
            throw new PlaceCatalogUnavailableException("The place catalog could not be read.", exception);
        }
    }

    private async Task<IReadOnlyList<PlaceCatalogRecord>> ReadWithinTransactionAsync(
        CancellationToken cancellationToken)
    {
        var places = await dbContext.Places
            .AsNoTracking()
            .Where(place => place.DeletedAt == null)
            .Include(place => place.MenuItems.Where(item => item.DeletedAt == null))
            .Include(place => place.Photos.Where(photo => photo.DeletedAt == null))
            .AsSplitQuery()
            .ToArrayAsync(cancellationToken);
        return places.Select(ToCatalogRecord).ToArray();
    }

    private static PlaceCatalogRecord ToCatalogRecord(Place place)
    {
        var (hoursState, openingHours) = ParseOpeningHours(place.OpeningHours);
        return new PlaceCatalogRecord(
            place.SourcePlaceId,
            place.Name,
            place.NameEn,
            place.CategoryCode,
            place.CategoryLabel,
            place.DistrictName,
            place.Address,
            place.Description,
            place.Latitude,
            place.Longitude,
            place.CoordinatePrecision,
            place.PriceLevel,
            place.TicketPriceVnd,
            place.IndoorOutdoor,
            place.TypicalDurationMin,
            hoursState,
            openingHours,
            place.OpeningHoursNote,
            ParseDataState(place.MenuDataState),
            place.MenuItems
                .OrderBy(item => item.SourceItemId, StringComparer.Ordinal)
                .Select(item => new CatalogMenuItem(
                    item.SourceItemId,
                    item.Name,
                    item.Kind,
                    item.PriceVnd))
                .ToArray(),
            place.Photos
                .Select(photo => new CatalogPhoto(
                    photo.Url,
                    photo.AltText,
                    photo.SourceUrl,
                    photo.License,
                    photo.Attribution,
                    photo.DisplayOrder))
                .ToArray(),
            place.Interests,
            ParseSources(place.Sources),
            place.PublicationState,
            IsHcmc: true,
            IsDeleted: false,
            place.PlanningRestricted);
    }

    private static CatalogDataState ParseDataState(string? state)
        => state switch
        {
            "valid" => CatalogDataState.Valid,
            "missing" => CatalogDataState.Missing,
            _ => CatalogDataState.Invalid
        };

    private static (CatalogDataState State, WeeklyOpeningHours? Hours) ParseOpeningHours(
        JsonElement? value)
    {
        if (value is null)
        {
            return (CatalogDataState.Missing, null);
        }

        var root = value.Value;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return (CatalogDataState.Invalid, null);
        }

        var days = new Dictionary<DayOfWeek, IReadOnlyList<OpeningPeriod>>();
        for (var index = 0; index < DayNames.Length; index++)
        {
            if (!root.TryGetProperty(DayNames[index], out var periods)
                || periods.ValueKind != JsonValueKind.Array)
            {
                return (CatalogDataState.Invalid, null);
            }

            var parsedPeriods = new List<OpeningPeriod>();
            foreach (var period in periods.EnumerateArray())
            {
                if (period.ValueKind != JsonValueKind.Array || period.GetArrayLength() != 2)
                {
                    return (CatalogDataState.Invalid, null);
                }

                var start = period[0];
                var end = period[1];
                if (start.ValueKind != JsonValueKind.String
                    || end.ValueKind != JsonValueKind.String
                    || !TryParseTime(start.GetString(), isClosing: false, out var opensAt)
                    || !TryParseTime(end.GetString(), isClosing: true, out var closesAt)
                    || closesAt <= opensAt)
                {
                    return (CatalogDataState.Invalid, null);
                }

                parsedPeriods.Add(new OpeningPeriod(opensAt, closesAt));
            }

            var day = (DayOfWeek)((index + 1) % 7);
            days.Add(day, parsedPeriods);
        }

        if (root.EnumerateObject().Count() != DayNames.Length)
        {
            return (CatalogDataState.Invalid, null);
        }

        var hours = new WeeklyOpeningHours(days);
        return IsValid(hours)
            ? (CatalogDataState.Valid, hours)
            : (CatalogDataState.Invalid, null);
    }

    private static bool TryParseTime(string? value, bool isClosing, out int minutes)
    {
        minutes = 0;
        if (value is null || value.Length != 5 || value[2] != ':'
            || !IsAsciiDigit(value[0]) || !IsAsciiDigit(value[1])
            || !IsAsciiDigit(value[3]) || !IsAsciiDigit(value[4]))
        {
            return false;
        }

        var hour = (value[0] - '0') * 10 + value[1] - '0';
        var minute = (value[3] - '0') * 10 + value[4] - '0';
        if (minute > 59 || hour > (isClosing ? 26 : 23)
            || (hour == 24 && !isClosing)
            || (hour == 26 && (!isClosing || minute != 0)))
        {
            return false;
        }

        minutes = hour * 60 + minute;
        return true;
    }

    private static bool IsAsciiDigit(char value) => value is >= '0' and <= '9';

    private static bool IsValid(WeeklyOpeningHours hours)
    {
        foreach (var periods in hours.Days.Values)
        {
            var ordered = periods.OrderBy(period => period.OpensAtMinutes).ToArray();
            for (var index = 0; index < ordered.Length; index++)
            {
                if (ordered[index].OpensAtMinutes is < 0 or > 1439
                    || ordered[index].ClosesAtMinutes <= ordered[index].OpensAtMinutes
                    || ordered[index].ClosesAtMinutes > 1560
                    || (index > 0 && ordered[index - 1].ClosesAtMinutes > ordered[index].OpensAtMinutes))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static List<CatalogSource> ParseSources(JsonElement sources)
    {
        if (sources.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var result = new List<CatalogSource>();
        foreach (var source in sources.EnumerateArray())
        {
            if (source.ValueKind != JsonValueKind.Object
                || !source.TryGetProperty("url", out var url)
                || url.ValueKind != JsonValueKind.String
                || !source.TryGetProperty("covers", out var covers)
                || covers.ValueKind != JsonValueKind.Array
                || covers.EnumerateArray().Any(item => item.ValueKind != JsonValueKind.String))
            {
                continue;
            }

            result.Add(new CatalogSource(
                url.GetString()!,
                covers.EnumerateArray().Select(item => item.GetString()!).ToArray()));
        }

        return result;
    }
}
