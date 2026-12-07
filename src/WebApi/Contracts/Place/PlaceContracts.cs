using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace AITravelPlanner.WebApi.Contracts.Place;

public sealed record CreateCheckInRequest
{
    public required string? PlaceId { get; init; }
}

public sealed record SavePlaceReviewRequest
{
    [Required]
    public int? Rating { get; init; }
}

public sealed record CheckInResponse(
    string Id,
    string PlaceId,
    DateTimeOffset CheckedInAt);

public sealed record PlaceReviewResponse(
    string PlaceId,
    int Rating,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record VisitedPlaceReviewResponse(int Rating, DateTime UpdatedAt);

public sealed record VisitedPlaceResponse(
    string PlaceId,
    string Name,
    string District,
    string Category,
    decimal Latitude,
    decimal Longitude,
    DateTimeOffset FirstCheckedInAt,
    DateTimeOffset LastCheckedInAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    VisitedPlaceReviewResponse? Review);
