using Domain.Shared;

namespace AITravelPlanner.Application.Graph1;

public interface IGraph1StartingPlaceValidator
{
    Task<Result> ValidateAsync(string startingPlaceId, CancellationToken cancellationToken);
}
