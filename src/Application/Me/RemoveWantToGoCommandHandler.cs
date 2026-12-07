using Application.Abstractions.Messaging;
using AITravelPlanner.Application.Abstractions.Repositories;
using Domain.Shared;

namespace AITravelPlanner.Application.Me;

public sealed class RemoveWantToGoCommandHandler(IMemberProfileRepository repository)
    : ICommandHandler<RemoveWantToGoCommand>
{
    public async Task<Result> Handle(
        RemoveWantToGoCommand request,
        CancellationToken cancellationToken)
    {
        var removed = await repository.RemoveWantToGoAsync(
            request.AccountId,
            request.PlaceId,
            cancellationToken);
        return removed
            ? Result.Success()
            : Result.Failure(Errors.NotFound);
    }
}
