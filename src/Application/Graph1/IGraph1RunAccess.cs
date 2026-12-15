using System.Text.Json;
using Domain.Shared;

namespace AITravelPlanner.Application.Graph1;

public interface IGraph1RunAccess
{
    Task<Result<JsonElement>> ListAsync(Guid accountId, Guid sessionId, CancellationToken cancellationToken);
    Task<Result<JsonElement>> ReadAsync(Guid accountId, Guid sessionId, Guid runId, CancellationToken cancellationToken);
    Task<Result<JsonElement>> ConfirmAsync(
        Guid accountId, Guid sessionId, Guid runId, JsonElement confirmation, CancellationToken cancellationToken);
}
