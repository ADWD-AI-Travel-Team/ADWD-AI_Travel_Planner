using Domain.Entities;
using Domain.Shared;

namespace AITravelPlanner.Application.Graph1;

public interface IGraph1ActiveGroupReader
{
    Task<Result<TravelGroup>> ReadForCreationAsync(
        Guid accountId,
        Guid sessionId,
        CancellationToken cancellationToken);
}
