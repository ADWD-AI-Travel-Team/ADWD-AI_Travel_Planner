using AITravelPlanner.Domain.Places;

namespace AITravelPlanner.Application.Places;

public sealed class ListPlaces(IPlaceCatalog catalog)
{
    private static readonly string[] DayNames = ["mon", "tue", "wed", "thu", "fri", "sat", "sun"];

    public async Task<PlacesPage> ExecuteAsync(PlacesQuery query, CancellationToken cancellationToken)
    {
        var records = await GetPublicRecordsAsync(cancellationToken);
        var filtered = records
            .Select(record => (Record: record, Eligibility: GetEligibility(record)))
            .Where(item =>
                (query.Category is null || item.Record.Category == query.Category)
                && (query.District is null || item.Record.District == query.District)
                && (query.PriceLevel is null || item.Record.PriceLevel == query.PriceLevel)
                && (!query.PlanningEligible || item.Eligibility.Eligible)
                && (query.VisitStart is null
                    || IsAvailableDuring(item.Record, query.VisitStart.Value, query.VisitEnd!.Value)))
            .OrderBy(item => item.Record.SourcePlaceId, StringComparer.Ordinal)
            .ToArray();

        var items = filtered
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(item => ToSummary(item.Record, item.Eligibility))
            .ToArray();
        var totalPages = filtered.Length == 0
            ? 0
            : (int)(((long)filtered.Length + query.PageSize - 1) / query.PageSize);

        return new PlacesPage(items, query.Page, query.PageSize, filtered.Length, totalPages);
    }

    public async Task<PlaceFiltersResponse> GetFiltersAsync(CancellationToken cancellationToken)
    {
        var records = await GetPublicRecordsAsync(cancellationToken);
        var categories = records
            .Select(record => new PlaceFilterOptionResponse(record.Category!, record.CategoryLabel!))
            .DistinctBy(option => option.Value, StringComparer.Ordinal)
            .OrderBy(option => option.Value, StringComparer.Ordinal)
            .ToArray();
        var districts = records
            .Select(record => new PlaceFilterOptionResponse(record.District!, record.District!))
            .DistinctBy(option => option.Value, StringComparer.Ordinal)
            .OrderBy(option => option.Value, StringComparer.Ordinal)
            .ToArray();
        PriceLevelFilterOptionResponse[] priceLevels =
        [
            new(1, "< 50,000 VND"),
            new(2, "50,000–150,000 VND"),
            new(3, "150,000–400,000 VND"),
            new(4, "> 400,000 VND")
        ];

        return new PlaceFiltersResponse(categories, districts, priceLevels);
    }

    public async Task<PlaceDetailResponse?> GetDetailAsync(
        string sourcePlaceId,
        CancellationToken cancellationToken)
    {
        var record = (await GetPublicRecordsAsync(cancellationToken))
            .SingleOrDefault(item => item.SourcePlaceId == sourcePlaceId);
        return record is null ? null : ToDetail(record, GetEligibility(record));
    }

    private async Task<PlaceCatalogRecord[]> GetPublicRecordsAsync(CancellationToken cancellationToken)
    {
        var snapshot = await catalog.ReadAsync(cancellationToken);
        var records = snapshot
            .Where(IsPublic)
            .ToArray();

        if (records.Select(record => record.SourcePlaceId).Distinct(StringComparer.Ordinal).Count()
            != records.Length)
        {
            throw new InvalidOperationException("Duplicate public place source ID.");
        }

        foreach (var record in records)
        {
            EnsurePublicDataIsValid(record);
        }

        return records;
    }

    private static bool IsPublic(PlaceCatalogRecord record)
        => record.IsHcmc
            && !record.IsDeleted
            && string.Equals(record.PublicationState, "published", StringComparison.Ordinal);

    private static void EnsurePublicDataIsValid(PlaceCatalogRecord record)
    {
        if (string.IsNullOrEmpty(record.SourcePlaceId)
            || string.IsNullOrWhiteSpace(record.Name)
            || string.IsNullOrWhiteSpace(record.Category)
            || string.IsNullOrWhiteSpace(record.CategoryLabel)
            || string.IsNullOrWhiteSpace(record.District)
            || string.IsNullOrWhiteSpace(record.Address)
            || string.IsNullOrWhiteSpace(record.Description)
            || record.Latitude is < -90 or > 90
            || record.Longitude is < -180 or > 180
            || record.CoordinatePrecision is not ("poi" or "street"))
        {
            throw new InvalidOperationException("Invalid required public place data.");
        }
    }

    private static PlanningEligibilityResponse GetEligibility(PlaceCatalogRecord record)
    {
        var reasons = new List<string>();
        if (record.OpeningHoursState == CatalogDataState.Missing)
        {
            reasons.Add("missing-opening-hours");
        }
        else if (record.OpeningHoursState == CatalogDataState.Invalid
            || record.OpeningHours is null
            || !IsValidOpeningHours(record.OpeningHours))
        {
            reasons.Add("invalid-opening-hours");
        }

        if (record.TicketPriceVnd is null)
        {
            reasons.Add("missing-ticket-price");
        }
        else if (record.TicketPriceVnd < 0)
        {
            reasons.Add("invalid-ticket-price");
        }

        if (record.IndoorOutdoor is not ("indoor" or "outdoor"))
        {
            reasons.Add("missing-required-data");
        }

        var menuState = GetMenuState(record);
        if (menuState == CatalogDataState.Missing)
        {
            reasons.Add("missing-menu");
        }
        else if (menuState == CatalogDataState.Invalid)
        {
            reasons.Add("invalid-menu");
        }

        if (record.PlanningRestricted)
        {
            reasons.Add("planning-restricted");
        }

        return new PlanningEligibilityResponse(reasons.Count == 0, reasons);
    }

    private static CatalogDataState GetMenuState(PlaceCatalogRecord record)
    {
        if (record.MenuState != CatalogDataState.Valid || record.MenuItems.Count == 0)
        {
            return record.MenuState == CatalogDataState.Invalid
                ? CatalogDataState.Invalid
                : CatalogDataState.Missing;
        }

        var itemIds = new HashSet<string>(StringComparer.Ordinal);
        return record.MenuItems.All(item =>
            !string.IsNullOrWhiteSpace(item.SourceItemId)
            && itemIds.Add(item.SourceItemId)
            && !string.IsNullOrWhiteSpace(item.Name)
            && item.Kind is "ticket" or "food" or "drink" or "service"
            && item.PriceVnd >= 0)
            ? CatalogDataState.Valid
            : CatalogDataState.Invalid;
    }

    private static bool IsValidOpeningHours(WeeklyOpeningHours hours)
    {
        if (hours.Days.Count != 7
            || Enum.GetValues<DayOfWeek>().Any(day => !hours.Days.ContainsKey(day)))
        {
            return false;
        }

        return hours.Days.Values.All(periods =>
        {
            var ordered = periods.OrderBy(period => period.OpensAtMinutes).ToArray();
            for (var index = 0; index < ordered.Length; index++)
            {
                var period = ordered[index];
                if (period.OpensAtMinutes is < 0 or > 1439
                    || period.ClosesAtMinutes <= period.OpensAtMinutes
                    || period.ClosesAtMinutes > 1560
                    || (index > 0 && ordered[index - 1].ClosesAtMinutes > period.OpensAtMinutes))
                {
                    return false;
                }
            }

            return true;
        });
    }

    private static bool IsAvailableDuring(
        PlaceCatalogRecord record,
        DateTimeOffset visitStart,
        DateTimeOffset visitEnd)
    {
        if (record.OpeningHoursState != CatalogDataState.Valid
            || record.OpeningHours is null
            || !IsValidOpeningHours(record.OpeningHours)
            || visitEnd <= visitStart)
        {
            return false;
        }

        if (visitEnd - visitStart >= TimeSpan.FromDays(7))
        {
            return record.OpeningHours.Days.Values.Any(periods => periods.Count > 0);
        }

        var firstDate = DateOnly.FromDateTime(visitStart.DateTime).AddDays(-1);
        var lastDate = DateOnly.FromDateTime(visitEnd.DateTime);
        for (var date = firstDate; date <= lastDate; date = date.AddDays(1))
        {
            var day = date.ToDateTime(TimeOnly.MinValue);
            foreach (var period in record.OpeningHours.Days[date.DayOfWeek])
            {
                var opensAt = new DateTimeOffset(day.AddMinutes(period.OpensAtMinutes), visitStart.Offset);
                var closesAt = new DateTimeOffset(day.AddMinutes(period.ClosesAtMinutes), visitStart.Offset);
                if (opensAt < visitEnd && closesAt > visitStart)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static PlaceSummaryResponse ToSummary(
        PlaceCatalogRecord record,
        PlanningEligibilityResponse eligibility)
        => new(
            record.SourcePlaceId,
            record.Name!,
            record.NameEn,
            record.Category!,
            record.CategoryLabel!,
            record.District!,
            record.Address!,
            record.Description!,
            record.PriceLevel is >= 1 and <= 4 ? record.PriceLevel : null,
            record.TicketPriceVnd is >= 0 ? record.TicketPriceVnd : null,
            record.IndoorOutdoor is "indoor" or "outdoor" ? record.IndoorOutdoor : null,
            record.TypicalDurationMin is > 0 ? record.TypicalDurationMin : null,
            GetPhotos(record).FirstOrDefault(),
            eligibility);

    private static PlaceDetailResponse ToDetail(
        PlaceCatalogRecord record,
        PlanningEligibilityResponse eligibility)
    {
        var summary = ToSummary(record, eligibility);
        var menuItems = GetMenuState(record) == CatalogDataState.Valid
            ? record.MenuItems
                .OrderBy(item => item.SourceItemId, StringComparer.Ordinal)
                .Select(item => new MenuItemResponse(item.SourceItemId, item.Name, item.Kind, item.PriceVnd))
                .ToArray()
            : [];
        var hours = record.OpeningHoursState == CatalogDataState.Valid
            && record.OpeningHours is not null
            && IsValidOpeningHours(record.OpeningHours)
            ? ToOpeningHoursResponse(record.OpeningHours)
            : null;
        var sources = record.Sources
            .Where(source => IsUsableUrl(source.Url) && source.Covers.Count > 0)
            .Select(source => new PlaceSourceResponse(source.Url, source.Covers.ToArray()))
            .ToArray();

        return new PlaceDetailResponse(
            summary.Id,
            summary.Name,
            summary.NameEn,
            summary.Category,
            summary.CategoryLabel,
            summary.District,
            summary.Address,
            summary.Description,
            summary.PriceLevel,
            summary.TicketPriceVnd,
            summary.IndoorOutdoor,
            summary.TypicalDurationMin,
            summary.Thumbnail,
            summary.PlanningEligibility,
            new CoordinatesResponse(record.Latitude!.Value, record.Longitude!.Value, record.CoordinatePrecision!),
            hours,
            record.OpeningHoursNote,
            menuItems,
            GetPhotos(record),
            record.Interests.ToArray(),
            sources);
    }

    private static Dictionary<string, IReadOnlyList<OpeningPeriodResponse>>
        ToOpeningHoursResponse(WeeklyOpeningHours hours)
    {
        var result = new Dictionary<string, IReadOnlyList<OpeningPeriodResponse>>(StringComparer.Ordinal);
        for (var index = 0; index < DayNames.Length; index++)
        {
            var day = (DayOfWeek)((index + 1) % 7);
            result.Add(day is DayOfWeek.Sunday ? "sun" : DayNames[index],
                hours.Days[day]
                    .OrderBy(period => period.OpensAtMinutes)
                    .Select(period => new OpeningPeriodResponse(
                        FormatMinutes(period.OpensAtMinutes),
                        FormatMinutes(period.ClosesAtMinutes)))
                    .ToArray());
        }

        return result;
    }

    private static string FormatMinutes(int minutes)
        => $"{minutes / 60:00}:{minutes % 60:00}";

    private static PlacePhotoResponse[] GetPhotos(PlaceCatalogRecord record)
        => record.Photos
            .Where(photo => IsUsableUrl(photo.Url)
                && IsUsableUrl(photo.SourceUrl)
                && !string.IsNullOrWhiteSpace(photo.AltText)
                && !string.IsNullOrWhiteSpace(photo.License)
                && !string.IsNullOrWhiteSpace(photo.Attribution)
                && photo.DisplayOrder >= 0)
            .OrderBy(photo => photo.DisplayOrder)
            .Select(photo => new PlacePhotoResponse(
                photo.Url,
                photo.AltText,
                photo.SourceUrl,
                photo.License,
                photo.Attribution,
                photo.DisplayOrder))
            .ToArray();

    private static bool IsUsableUrl(string url)
        => Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && uri.Scheme is "http" or "https";
}
