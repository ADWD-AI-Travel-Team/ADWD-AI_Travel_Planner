using System.Text.Json;
using Domain.Shared;

namespace AITravelPlanner.Application.Graph1;

public interface IGraph1ProposalWriter
{
    Task<Result<Guid>> StoreAsync(
        Graph1McpCredentials credentials, JsonElement proposal, CancellationToken cancellationToken);
}
