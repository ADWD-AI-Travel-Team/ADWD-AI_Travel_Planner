namespace AITravelPlanner.Application.DTOs;

public enum ReviewWriteStatus
{
    Created,
    Existing,
    PlaceNotFound,
    CheckInRequired
}

public sealed record ReviewWriteResult(
    ReviewWriteStatus Status,
    ReviewDto? Review);
