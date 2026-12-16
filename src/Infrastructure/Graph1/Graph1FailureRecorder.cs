using AITravelPlanner.Application.Graph1;
using Domain.Shared;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AITravelPlanner.Infrastructure.Graph1;

public sealed class Graph1FailureRecorder(AppDbContext dbContext, IGraph1McpGuard guard) : IGraph1FailureRecorder
{
    private static readonly HashSet<string> AllowedCodes = new(StringComparer.Ordinal)
    {
        "insufficient-candidates", "candidate-repair-limit", "candidate-time-limit", "candidate-tool-limit",
        "provider-unavailable", "model-input-too-large", "worker-interrupted", "synthetic-fixture-required"
    };
    private static readonly HashSet<string> AllowedWarningCodes = new(StringComparer.Ordinal)
    {
        "candidate-time-limit"
    };
    private static readonly Error InvalidFailure = new(
        "https://ai-travel.example/problems/invalid-internal-request",
        "The failure code is not allowed.", "invalid-internal-request");

    public async Task<Result> RecordAsync(
        Graph1McpCredentials credentials, string code, CancellationToken cancellationToken)
    {
        if (!AllowedCodes.Contains(code))
            return Result.Failure(InvalidFailure);
        var authorization = await guard.BeginOperationAsync(credentials, cancellationToken);
        if (authorization.IsFailure)
            return authorization;
        try
        {
            var run = await dbContext.AgentRuns.SingleAsync(item => item.RunId == credentials.RunId, cancellationToken);
            run.Status = "failed";
            run.FailureCode = code;
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await guard.CompleteOperationAsync(false, CancellationToken.None);
            throw;
        }
        return await guard.CompleteOperationAsync(true, cancellationToken);
    }

    public async Task<Result> RecordWarningAsync(
        Graph1McpCredentials credentials, string code, CancellationToken cancellationToken)
    {
        if (!AllowedWarningCodes.Contains(code))
            return Result.Failure(InvalidFailure);
        var authorization = await guard.BeginOperationAsync(credentials, cancellationToken);
        if (authorization.IsFailure)
            return authorization;
        try
        {
            var run = await dbContext.AgentRuns.SingleAsync(item => item.RunId == credentials.RunId, cancellationToken);
            run.Status = "limit_reached";
            run.FailureCode = code;
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await guard.CompleteOperationAsync(false, CancellationToken.None);
            throw;
        }
        return await guard.CompleteOperationAsync(true, cancellationToken);
    }
}
