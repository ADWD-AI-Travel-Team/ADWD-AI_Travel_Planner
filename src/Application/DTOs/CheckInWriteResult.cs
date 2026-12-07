namespace AITravelPlanner.Application.DTOs;

public enum CheckInWriteStatus
{
    Created,
    AlreadyExists,
    PlaceNotFound
}

public sealed record CheckInWriteResult(
    CheckInWriteStatus Status,
    CheckInDto? CheckIn);
