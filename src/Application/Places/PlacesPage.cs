using AITravelPlanner.Domain.Places;

namespace AITravelPlanner.Application.Places;

public sealed record PlacesQuery(
    int Page = 1,
    int PageSize = 10,
    string? Category = null,
    string? District = null,
    int? PriceLevel = null,
    bool PlanningEligible = false,
    DateTimeOffset? VisitStart = null,
    DateTimeOffset? VisitEnd = null);

public sealed record PlanningEligibilityResponse(bool Eligible, IReadOnlyList<string> Reasons);

public sealed record PlacePhotoResponse(
    string Url,
    string AltText,
    string SourceUrl,
    string License,
    string Attribution,
    int DisplayOrder);

public sealed record PlaceSummaryResponse(
    string Id,
    string Name,
    string? NameEn,
    string Category,
    string CategoryLabel,
    string District,
    string Address,
    string Description,
    int? PriceLevel,
    long? TicketPriceVnd,
    string? IndoorOutdoor,
    int? TypicalDurationMin,
    PlacePhotoResponse? Thumbnail,
    PlanningEligibilityResponse PlanningEligibility);

public sealed record PlaceFilterOptionResponse(string Value, string Label);

public sealed record PriceLevelFilterOptionResponse(int Value, string Label);

public sealed record PlaceFiltersResponse(
    IReadOnlyList<PlaceFilterOptionResponse> Categories,
    IReadOnlyList<PlaceFilterOptionResponse> Districts,
    IReadOnlyList<PriceLevelFilterOptionResponse> PriceLevels);

public sealed record PlacesPage(
    IReadOnlyList<PlaceSummaryResponse> Items,
    int Page,
    int PageSize,
    int TotalItems,
    int TotalPages);

public sealed record OpeningPeriodResponse(string OpensAt, string ClosesAt);

public sealed record PlaceDetailResponse(
    string Id,
    string Name,
    string? NameEn,
    string Category,
    string CategoryLabel,
    string District,
    string Address,
    string Description,
    int? PriceLevel,
    long? TicketPriceVnd,
    string? IndoorOutdoor,
    int? TypicalDurationMin,
    PlacePhotoResponse? Thumbnail,
    PlanningEligibilityResponse PlanningEligibility,
    CoordinatesResponse Coordinates,
    IReadOnlyDictionary<string, IReadOnlyList<OpeningPeriodResponse>>? OpeningHours,
    string? OpeningHoursNote,
    IReadOnlyList<MenuItemResponse> MenuItems,
    IReadOnlyList<PlacePhotoResponse> Photos,
    IReadOnlyList<string> Interests,
    IReadOnlyList<PlaceSourceResponse> Sources);

public sealed record CoordinatesResponse(decimal Latitude, decimal Longitude, string Precision);

public sealed record MenuItemResponse(string Id, string Name, string Kind, long PriceVnd);

public sealed record PlaceSourceResponse(string Url, IReadOnlyList<string> Covers);
