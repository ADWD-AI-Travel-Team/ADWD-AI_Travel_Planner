using System.Text.Json;

namespace AITravelPlanner.Application.Graph1;

public interface IGraph1ItineraryDraftReader
{
    Task<JsonElement?> ReadAsync(Guid runId, CancellationToken cancellationToken);
}
