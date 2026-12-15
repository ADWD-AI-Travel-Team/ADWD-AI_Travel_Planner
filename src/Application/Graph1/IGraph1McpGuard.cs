using Domain.Shared;

namespace AITravelPlanner.Application.Graph1;

public sealed record Graph1McpCredentials(
    Guid RunId,
    Guid LeaseId,
    long FencingToken,
    string Capability,
    string WorkerStage = "graph1");

public interface IGraph1McpGuard : IAsyncDisposable
{
    bool HasCatalogLock { get; }
    Task<Result> ReserveAsync(Graph1McpCredentials credentials, CancellationToken cancellationToken);
    Task<Result> BeginOperationAsync(
        Graph1McpCredentials credentials, CancellationToken cancellationToken,
        bool lockCatalog = false, bool allowReady = false);
    Task<Result> CompleteOperationAsync(bool commit, CancellationToken cancellationToken);
}
