using Domain.Shared;

namespace AITravelPlanner.Application.Graph1;

public enum Graph1CreationDisposition
{
    Created,
    InProgressReplay,
    TerminalReplay
}

public sealed record Graph1CreationResult(
    Guid RunId, Graph1CreationDisposition Disposition, long? CommittedTimestamp = null);

public interface IGraph1RunCreator
{
    Task<Result<Graph1CreationResult>> CreateAsync(
        Guid accountId,
        Guid sessionId,
        Graph1CreateRequest request,
        CancellationToken cancellationToken);
}
