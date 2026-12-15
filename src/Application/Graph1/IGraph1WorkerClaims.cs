using Domain.Shared;

namespace AITravelPlanner.Application.Graph1;

/// <summary>Lease and run capability issued to an authenticated worker.</summary>
public sealed record Graph1WorkerClaim(
    Guid LeaseId,
    string FencingToken,
    DateTimeOffset ExpiresAt,
    string Capability);

public interface IGraph1WorkerClaims
{
    Task<Result<Graph1WorkerClaim>> ClaimAsync(
        Guid runId,
        Guid commandId,
        CancellationToken cancellationToken);

    Task<Result<Graph1WorkerClaim>> ClaimGraph2Async(
        Guid runId,
        CancellationToken cancellationToken);

    Task<Result<DateTimeOffset>> RenewAsync(Graph1McpCredentials credentials, CancellationToken cancellationToken);
}
