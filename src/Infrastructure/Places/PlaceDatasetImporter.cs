using System.Text.Json;
using System.Text.Json.Serialization;
using AITravelPlanner.Domain.Places;
using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AITravelPlanner.Infrastructure.Places;

public sealed class PlaceDatasetImporter(AppDbContext dbContext) : IPlaceDatasetImporter
{
    private const int ExpectedPlaceCount = 150;
    private const int ExpectedMenuItemCount = 602;
    private static readonly string[] OpeningDayKeys =
        ["mon", "tue", "wed", "thu", "fri", "sat", "sun"];
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    private static readonly HashSet<string> Categories = new(StringComparer.Ordinal)
    {
        "museum", "landmark", "religious_site", "park_nature", "entertainment",
        "art_culture", "shopping_mall", "market", "street_food", "restaurant",
        "cafe", "nightlife"
    };

    private static readonly HashSet<string> Districts = new(StringComparer.Ordinal)
    {
        "Bình Tân", "Bình Thạnh", "Cần Giờ", "Củ Chi", "Gò Vấp", "Phú Nhuận",
        "Quận 1", "Quận 10", "Quận 11", "Quận 3", "Quận 4", "Quận 5", "Quận 6",
        "Quận 7", "Quận 8", "Tân Bình", "Tân Phú", "Thủ Đức",
        "Thủ Đức (Quận 2)", "Thủ Đức (Quận 9)"
    };

    private static readonly HashSet<string> MenuCategoriesRequiringThreeToEightItems =
        new(["restaurant", "cafe", "nightlife", "shopping_mall"], StringComparer.Ordinal);

    public async Task ImportAsync(
        string placesFilePath,
        string menuItemsFilePath,
        CancellationToken cancellationToken)
    {
        var placesJson = await File.ReadAllTextAsync(placesFilePath, cancellationToken);
        var menuItemsJson = await File.ReadAllTextAsync(menuItemsFilePath, cancellationToken);
        var dataset = ValidateAndParse(placesJson, menuItemsJson);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var sourceIds = dataset.Places.Select(place => place.Id!).ToArray();
        var existingPlaces = await dbContext.Places
            .Include(place => place.MenuItems)
            .Where(place => sourceIds.Contains(place.SourcePlaceId))
            .ToDictionaryAsync(place => place.SourcePlaceId, StringComparer.Ordinal, cancellationToken);

        foreach (var source in dataset.Places)
        {
            if (!existingPlaces.TryGetValue(source.Id!, out var place))
            {
                place = new Place
                {
                    SourcePlaceId = source.Id!,
                    PublicationState = "published",
                    PlanningRestricted = false
                };
                dbContext.Places.Add(place);
            }

            ApplyPlace(source, place);
            ApplyMenuItems(dataset.MenuItemsByPlaceId[source.Id!], place);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public static async Task ValidateFilesAsync(
        string placesFilePath,
        string menuItemsFilePath,
        CancellationToken cancellationToken)
    {
        var placesJson = await File.ReadAllTextAsync(placesFilePath, cancellationToken);
        var menuItemsJson = await File.ReadAllTextAsync(menuItemsFilePath, cancellationToken);
        _ = ValidateAndParse(placesJson, menuItemsJson);
    }

    private static ValidatedDataset ValidateAndParse(string placesJson, string menuItemsJson)
    {
        var places = JsonSerializer.Deserialize<PlaceFileRecord[]>(placesJson, JsonOptions)
            ?? throw new InvalidDataException("The places dataset is empty or invalid.");
        var menuItems = JsonSerializer.Deserialize<MenuItemFileRecord[]>(menuItemsJson, JsonOptions)
            ?? throw new InvalidDataException("The menu-items dataset is empty or invalid.");

        if (places.Length != ExpectedPlaceCount || menuItems.Length != ExpectedMenuItemCount)
        {
            throw new InvalidDataException(
                $"Expected {ExpectedPlaceCount} places and {ExpectedMenuItemCount} menu items.");
        }

        var placesById = new Dictionary<string, PlaceFileRecord>(StringComparer.Ordinal);
        foreach (var place in places)
        {
            if (place is null)
            {
                throw new InvalidDataException("The places dataset contains an invalid place record.");
            }

            ValidatePlace(place);
            if (!placesById.TryAdd(place.Id!, place))
            {
                throw new InvalidDataException("The places dataset contains a duplicate source ID.");
            }
        }

        var itemsByPlaceId = placesById.Keys.ToDictionary(
            id => id,
            _ => new List<MenuItemFileRecord>(),
            StringComparer.Ordinal);
        var itemIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in menuItems)
        {
            if (item is null)
            {
                throw new InvalidDataException("The menu-items dataset contains an invalid item.");
            }

            ValidateMenuItem(item);
            if (!itemIds.Add(item.ItemId!)
                || !itemsByPlaceId.TryGetValue(item.PlaceId!, out var linkedItems))
            {
                throw new InvalidDataException("A menu item has a duplicate ID or unknown place link.");
            }

            linkedItems.Add(item);
        }

        foreach (var place in places)
        {
            var linkedItems = itemsByPlaceId[place.Id!];
            if (linkedItems.Count == 0
                || (MenuCategoriesRequiringThreeToEightItems.Contains(place.Category!)
                    && linkedItems.Count is < 3 or > 8))
            {
                throw new InvalidDataException("A place has an invalid complete menu set.");
            }
        }

        return new ValidatedDataset(
            places,
            itemsByPlaceId.ToDictionary(
                item => item.Key,
                item => (IReadOnlyList<MenuItemFileRecord>)item.Value,
                StringComparer.Ordinal));
    }

    private static void ValidatePlace(PlaceFileRecord place)
    {
        if (!IsSourcePlaceId(place.Id)
            || string.IsNullOrWhiteSpace(place.Name)
            || !Categories.Contains(place.Category ?? string.Empty)
            || string.IsNullOrWhiteSpace(place.CategoryLabel)
            || !Districts.Contains(place.District ?? string.Empty)
            || string.IsNullOrWhiteSpace(place.Address)
            || string.IsNullOrWhiteSpace(place.Description)
            || place.Latitude is < -90 or > 90
            || place.Longitude is < -180 or > 180
            || place.CoordinatePrecision is not ("poi" or "street")
            || (place.TicketPriceVnd is < 0)
            || (place.PriceLevel is not null and (< 1 or > 4))
            || (place.TypicalDurationMin is not null and <= 0)
            || place.IndoorOutdoor is not ("indoor" or "outdoor")
            || (place.OpeningHours is not null && !IsValidOpeningHours(place.OpeningHours))
            || place.Sources is not { Count: > 0 }
            || place.Sources.Any(source =>
                source is null
                || !IsHttpUrl(source.Url)
                || source.Covers is null
                || source.Covers.Any(cover =>
                    cover is not ("hours" or "prices" or "menu" or "address" or "status"))))
        {
            throw new InvalidDataException("The places dataset contains an invalid place record.");
        }
    }

    private static void ValidateMenuItem(MenuItemFileRecord item)
    {
        if (!IsSourceItemId(item.ItemId)
            || !IsSourcePlaceId(item.PlaceId)
            || string.IsNullOrWhiteSpace(item.Name)
            || item.Kind is not ("ticket" or "food" or "drink" or "service")
            || item.PriceVnd is null or < 0)
        {
            throw new InvalidDataException("The menu-items dataset contains an invalid item.");
        }
    }

    private static bool IsValidOpeningHours(Dictionary<string, string[][]>? hours)
    {
        if (hours is null
            || hours.Count != 7
            || !OpeningDayKeys.All(hours.ContainsKey))
        {
            return false;
        }

        foreach (var periods in hours.Values)
        {
            if (periods is null)
            {
                return false;
            }

            var previousClose = -1;
            foreach (var period in periods)
            {
                if (period is not { Length: 2 }
                    || !TryParseTime(period[0], false, out var opensAt)
                    || !TryParseTime(period[1], true, out var closesAt)
                    || opensAt >= closesAt
                    || opensAt < previousClose)
                {
                    return false;
                }

                previousClose = closesAt;
            }
        }

        return true;
    }

    private static bool TryParseTime(string? value, bool closing, out int minutes)
    {
        minutes = 0;
        if (value is null || value.Length != 5 || value[2] != ':'
            || value[0] is < '0' or > '9' || value[1] is < '0' or > '9'
            || value[3] is < '0' or > '9' || value[4] is < '0' or > '9')
        {
            return false;
        }

        var hour = (value[0] - '0') * 10 + value[1] - '0';
        var minute = (value[3] - '0') * 10 + value[4] - '0';
        if (minute > 59 || hour > (closing ? 26 : 23)
            || (hour == 26 && (!closing || minute != 0)))
        {
            return false;
        }

        minutes = hour * 60 + minute;
        return true;
    }

    private static bool IsSourcePlaceId(string? value)
        => value is { Length: 4 }
            && value[0] == 'p'
            && value.Skip(1).All(character => character is >= '0' and <= '9');

    private static bool IsSourceItemId(string? value)
    {
        if (value is null)
        {
            return false;
        }

        var separator = value.IndexOf("-m", StringComparison.Ordinal);
        return separator == 4
            && IsSourcePlaceId(value[..separator])
            && value[(separator + 2)..].Length > 0
            && value[(separator + 2)..].All(character => character is >= '0' and <= '9');
    }

    private static bool IsHttpUrl(string? value)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && uri.Scheme is "http" or "https";

    private static void ApplyPlace(PlaceFileRecord source, Place target)
    {
        target.Name = source.Name!;
        target.NameEn = source.NameEn;
        target.CategoryCode = source.Category!;
        target.CategoryLabel = source.CategoryLabel!;
        target.DistrictName = source.District!;
        target.Address = source.Address!;
        target.Description = source.Description!;
        target.Latitude = source.Latitude!.Value;
        target.Longitude = source.Longitude!.Value;
        target.CoordinatePrecision = source.CoordinatePrecision!;
        target.PriceLevel = source.PriceLevel is null ? null : (short)source.PriceLevel.Value;
        target.TicketPriceVnd = source.TicketPriceVnd;
        target.IndoorOutdoor = source.IndoorOutdoor;
        target.TypicalDurationMin = source.TypicalDurationMin;
        target.OpeningHours = source.OpeningHours is null
            ? null
            : JsonSerializer.SerializeToElement(source.OpeningHours);
        target.OpeningHoursNote = source.OpeningHoursNote;
        target.Interests = source.Interests ?? [];
        target.Sources = JsonSerializer.SerializeToElement(source.Sources);
        target.MenuDataState = "valid";
    }

    private void ApplyMenuItems(
        IReadOnlyList<MenuItemFileRecord> sourceItems,
        Place target)
    {
        var existingBySourceId = target.MenuItems
            .Where(item => item.DeletedAt is null)
            .ToDictionary(
            item => item.SourceItemId,
            StringComparer.Ordinal);
        var retainedIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var source in sourceItems)
        {
            retainedIds.Add(source.ItemId!);
            if (!existingBySourceId.TryGetValue(source.ItemId!, out var item))
            {
                var deletedMatch = target.MenuItems.SingleOrDefault(candidate =>
                    candidate.SourceItemId == source.ItemId);
                if (deletedMatch is not null)
                {
                    dbContext.MenuItems.Remove(deletedMatch);
                }

                item = new MenuItem { PlaceId = target.Id };
                target.MenuItems.Add(item);
            }

            item.SourceItemId = source.ItemId!;
            item.Name = source.Name!;
            item.Kind = source.Kind!;
            item.PriceVnd = source.PriceVnd!.Value;
        }

        var removedItems = target.MenuItems
            .Where(item => !retainedIds.Contains(item.SourceItemId))
            .ToArray();
        if (removedItems.Length > 0)
        {
            dbContext.MenuItems.RemoveRange(removedItems);
        }
    }

    private sealed record ValidatedDataset(
        IReadOnlyList<PlaceFileRecord> Places,
        IReadOnlyDictionary<string, IReadOnlyList<MenuItemFileRecord>> MenuItemsByPlaceId);

    private sealed record PlaceFileRecord(
        [property: JsonPropertyName("id")] string? Id,
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("name_en")] string? NameEn,
        [property: JsonPropertyName("category")] string? Category,
        [property: JsonPropertyName("category_vi")] string? CategoryLabel,
        [property: JsonPropertyName("district")] string? District,
        [property: JsonPropertyName("address")] string? Address,
        [property: JsonPropertyName("lat")] decimal? Latitude,
        [property: JsonPropertyName("lon")] decimal? Longitude,
        [property: JsonPropertyName("coord_precision")] string? CoordinatePrecision,
        [property: JsonPropertyName("description")] string? Description,
        [property: JsonPropertyName("indoor_outdoor")] string? IndoorOutdoor,
        [property: JsonPropertyName("ticket_price_vnd")] long? TicketPriceVnd,
        [property: JsonPropertyName("price_level")] int? PriceLevel,
        [property: JsonPropertyName("typical_duration_min")] int? TypicalDurationMin,
        [property: JsonPropertyName("opening_hours")] Dictionary<string, string[][]>? OpeningHours,
        [property: JsonPropertyName("opening_hours_note")] string? OpeningHoursNote,
        [property: JsonPropertyName("interests")] string[]? Interests,
        [property: JsonPropertyName("sources")] List<SourceFileRecord>? Sources);

    private sealed record SourceFileRecord(
        [property: JsonPropertyName("url")] string? Url,
        [property: JsonPropertyName("covers")] string[]? Covers);

    private sealed record MenuItemFileRecord(
        [property: JsonPropertyName("item_id")] string? ItemId,
        [property: JsonPropertyName("place_id")] string? PlaceId,
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("kind")] string? Kind,
        [property: JsonPropertyName("price_vnd")] long? PriceVnd);
}
