using AITravelPlanner.Application.Graph1;
using AITravelPlanner.Application.Mcp;
using Domain.Shared;

namespace AITravelPlanner.ContractTests;

internal sealed class Graph1McpTestGuard(IMcpToolService tools) : IGraph1McpGuard
{
    public bool HasCatalogLock => false;
    public Task<Result> ReserveAsync(Graph1McpCredentials credentials, CancellationToken cancellationToken)
        => tools.RegisterAttemptAsync(credentials.RunId, cancellationToken);

    public Task<Result> BeginOperationAsync(
        Graph1McpCredentials credentials, CancellationToken cancellationToken,
        bool lockCatalog = false, bool allowReady = false)
        => Task.FromResult(Result.Success());

    public Task<Result> CompleteOperationAsync(bool commit, CancellationToken cancellationToken)
        => Task.FromResult(Result.Success());

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    public static void AddHeaders(HttpClient client)
    {
        client.DefaultRequestHeaders.Add("X-Run-Capability", "synthetic-run-capability");
        client.DefaultRequestHeaders.Add("X-Lease-Id", "66666666-6666-4666-8666-666666666666");
        client.DefaultRequestHeaders.Add("X-Fencing-Token", "1");
    }
}
