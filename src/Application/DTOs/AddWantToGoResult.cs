namespace AITravelPlanner.Application.DTOs;

public enum AddWantToGoStatus
{
    Created,
    PlaceNotFound,
    AlreadyExists
}

public sealed record AddWantToGoResult(
    AddWantToGoStatus Status,
    WantToGoEntryDto? Entry);
