using Domain.Shared;

namespace AITravelPlanner.Application.Graph1;

public interface IGraph1FailureRecorder
{
    Task<Result> RecordAsync(Graph1McpCredentials credentials, string code, CancellationToken cancellationToken);
}
