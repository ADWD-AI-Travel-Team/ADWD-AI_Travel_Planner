namespace AITravelPlanner.Application.DTOs;

public sealed record WantToGoEntryDto(
    string PlaceId,
    string Name,
    string District,
    string Category,
    DateTimeOffset SavedAt);
