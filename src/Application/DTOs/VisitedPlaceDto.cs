namespace AITravelPlanner.Application.DTOs;

public sealed record VisitedPlaceDto(
    string PlaceId,
    string Name,
    string District,
    string Category,
    decimal Latitude,
    decimal Longitude,
    DateTimeOffset FirstCheckedInAt,
    DateTimeOffset LastCheckedInAt,
    VisitedPlaceReviewDto? Review);
