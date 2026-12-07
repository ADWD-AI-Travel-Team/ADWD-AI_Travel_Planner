namespace AITravelPlanner.Application.DTOs;

public sealed record ReviewDto(
    string PlaceId,
    int Rating,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record VisitedPlaceReviewDto(int Rating, DateTime UpdatedAt);

public sealed record ReviewWriteOutcome(bool Created, ReviewDto Review);
