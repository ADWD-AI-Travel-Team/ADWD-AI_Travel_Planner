namespace AITravelPlanner.Domain.Places;

public enum CatalogDataState
{
    Valid,
    Missing,
    Invalid
}

public sealed record OpeningPeriod(int OpensAtMinutes, int ClosesAtMinutes);

public sealed record WeeklyOpeningHours(
    IReadOnlyDictionary<DayOfWeek, IReadOnlyList<OpeningPeriod>> Days);

public sealed record CatalogMenuItem(
    string SourceItemId,
    string Name,
    string Kind,
    long PriceVnd);

public sealed record CatalogPhoto(
    string Url,
    string AltText,
    string SourceUrl,
    string License,
    string Attribution,
    int DisplayOrder);

public sealed record CatalogSource(
    string Url,
    IReadOnlyList<string> Covers);

public sealed record PlaceCatalogRecord(
    string SourcePlaceId,
    string? Name,
    string? NameEn,
    string? Category,
    string? CategoryLabel,
    string? District,
    string? Address,
    string? Description,
    decimal? Latitude,
    decimal? Longitude,
    string? CoordinatePrecision,
    int? PriceLevel,
    long? TicketPriceVnd,
    string? IndoorOutdoor,
    int? TypicalDurationMin,
    CatalogDataState OpeningHoursState,
    WeeklyOpeningHours? OpeningHours,
    string? OpeningHoursNote,
    CatalogDataState MenuState,
    IReadOnlyList<CatalogMenuItem> MenuItems,
    IReadOnlyList<CatalogPhoto> Photos,
    IReadOnlyList<string> Interests,
    IReadOnlyList<CatalogSource> Sources,
    string PublicationState,
    bool IsHcmc,
    bool IsDeleted,
    bool PlanningRestricted);
