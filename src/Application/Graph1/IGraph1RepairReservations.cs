using Domain.Shared;

namespace AITravelPlanner.Application.Graph1;

public interface IGraph1RepairReservations
{
    Task<Result<int>> ReserveAsync(Graph1McpCredentials credentials, Guid attemptId, CancellationToken cancellationToken);
}
