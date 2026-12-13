using Domain.Shared;

namespace AITravelPlanner.Application.Graph1;

public interface IGraph1CandidateCompletion
{
    Task<Result> CompleteAsync(Graph1McpCredentials credentials, Guid proposalVersion, CancellationToken cancellationToken);
}
