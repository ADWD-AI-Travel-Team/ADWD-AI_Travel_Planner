using Application.Abstractions.Messaging;
using AITravelPlanner.Application.Abstractions.Repositories;
using AITravelPlanner.Application.DTOs;
using Domain.Shared;

namespace AITravelPlanner.Application.Place;

public sealed class CreateCheckInCommandHandler(IPlaceRepository repository)
    : ICommandHandler<CreateCheckInCommand, CheckInWriteOutcome>
{
    public async Task<Result<CheckInWriteOutcome>> Handle(
        CreateCheckInCommand request,
        CancellationToken cancellationToken)
    {
        var result = await repository.CreateCheckInAsync(
            request.AccountId,
            request.PlaceId,
            cancellationToken);

        return result.Status switch
        {
            CheckInWriteStatus.Created when result.CheckIn is not null =>
                Result.Success(new CheckInWriteOutcome(true, result.CheckIn)),
            CheckInWriteStatus.AlreadyExists when result.CheckIn is not null =>
                Result.Success(new CheckInWriteOutcome(false, result.CheckIn)),
            CheckInWriteStatus.PlaceNotFound =>
                Result.Failure<CheckInWriteOutcome>(PlaceErrors.NotFound),
            _ => Result.Failure<CheckInWriteOutcome>(PlaceErrors.Internal)
        };
    }
}
