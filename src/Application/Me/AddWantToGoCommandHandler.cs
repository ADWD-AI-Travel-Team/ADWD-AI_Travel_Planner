using Application.Abstractions.Messaging;
using AITravelPlanner.Application.DTOs;
using AITravelPlanner.Application.Abstractions.Repositories;
using Domain.Shared;

namespace AITravelPlanner.Application.Me;

public sealed class AddWantToGoCommandHandler(IMemberProfileRepository repository)
    : ICommandHandler<AddWantToGoCommand, WantToGoEntryDto>
{
    public async Task<Result<WantToGoEntryDto>> Handle(
        AddWantToGoCommand request,
        CancellationToken cancellationToken)
    {
        var result = await repository.AddWantToGoAsync(
            request.AccountId,
            request.PlaceId,
            cancellationToken);

        return result.Status switch
        {
            AddWantToGoStatus.Created when result.Entry is not null =>
                Result.Success(result.Entry),
            AddWantToGoStatus.PlaceNotFound =>
                Result.Failure<WantToGoEntryDto>(Errors.NotFound),
            AddWantToGoStatus.AlreadyExists =>
                Result.Failure<WantToGoEntryDto>(Errors.Conflict),
            _ => Result.Failure<WantToGoEntryDto>(Errors.Internal)
        };
    }
}
