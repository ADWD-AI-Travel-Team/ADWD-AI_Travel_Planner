namespace AITravelPlanner.Application.DTOs;

public sealed record CheckInDto(
    string Id,
    string PlaceId,
    DateTimeOffset CheckedInAt);

public sealed record CheckInWriteOutcome(bool Created, CheckInDto CheckIn);
