using System.Data;
using System.Security.Cryptography;
using System.Text;
using AITravelPlanner.Application.Graph1;
using Domain.Entities;
using Domain.Shared;
using Infrastructure.Persistence;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace AITravelPlanner.Infrastructure.Graph1;

public sealed class Graph1McpGuard(AppDbContext dbContext, ILogger<Graph1McpGuard> logger) : IGraph1McpGuard
{
    private static readonly Error InvalidCapability = ErrorFor(
        "run-capability-invalid", "The run capability is missing or invalid.");
    private static readonly Error LeaseNotCurrent = ErrorFor(
        "lease-not-current", "The worker lease is no longer current.");
    private static readonly Error ContextChanged = ErrorFor(
        "planning-context-changed", "The planning group membership changed.");
    private static readonly Error LimitReached = ErrorFor(
        "tool-call-limit-reached", "This attempt would exceed the run tool-call limit.");
    private IDbContextTransaction? operation;
    private DateTimeOffset? operationLeaseExpiresAt;
    public bool HasCatalogLock { get; private set; }

    public async Task<Result> ReserveAsync(Graph1McpCredentials credentials, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await using var transaction = await dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.RepeatableRead, cancellationToken);
                var authorization = await AuthorizeAsync(credentials, cancellationToken);
                if (authorization.IsFailure)
                    return Result.Failure(authorization.Error);

                if (authorization.Value.ToolCallCount >= 12)
                {
                    logger.LogWarning("Graph 1 tool call blocked at the limit for run {RunId}.", credentials.RunId);
                    return Result.Failure(LimitReached);
                }

                authorization.Value.ToolCallCount++;
                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                dbContext.ChangeTracker.Clear();
                return Result.Success();
            }
            catch (Exception exception) when (attempt < 2 && PostgresTransactionErrors.IsRetryableTransactionConflict(exception))
            {
                dbContext.ChangeTracker.Clear();
            }
        }
    }

    public async Task<Result> BeginOperationAsync(
        Graph1McpCredentials credentials, CancellationToken cancellationToken,
        bool lockCatalog = false, bool allowReady = false)
    {
        if (operation is not null)
            throw new InvalidOperationException("A Graph 1 tool operation is already active.");

        for (var attempt = 0; ; attempt++)
        {
            operation = await dbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
            try
            {
                if (lockCatalog)
                {
                    await dbContext.Database.ExecuteSqlRawAsync(
                        "LOCK TABLE places, menu_items IN SHARE MODE", cancellationToken);
                    HasCatalogLock = true;
                }
                var authorization = await AuthorizeAsync(credentials, cancellationToken, allowReady);
                if (authorization.IsFailure)
                {
                    await CompleteOperationAsync(false, cancellationToken);
                    return Result.Failure(authorization.Error);
                }

                operationLeaseExpiresAt = authorization.Value.WorkerLeaseExpiresAt;
                return Result.Success();
            }
            catch (Exception exception) when (attempt < 2 && PostgresTransactionErrors.IsRetryableTransactionConflict(exception))
            {
                await CompleteOperationAsync(false, cancellationToken);
                dbContext.ChangeTracker.Clear();
            }
            catch
            {
                await CompleteOperationAsync(false, cancellationToken);
                throw;
            }
        }
    }

    public async Task<Result> CompleteOperationAsync(bool commit, CancellationToken cancellationToken)
    {
        var transaction = operation
            ?? throw new InvalidOperationException("No Graph 1 tool operation is active.");
        operation = null;
        try
        {
            if (commit && (operationLeaseExpiresAt is null
                || operationLeaseExpiresAt <= await DatabaseTimeAsync(cancellationToken)))
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result.Failure(LeaseNotCurrent);
            }
            if (commit)
                await transaction.CommitAsync(cancellationToken);
            else
                await transaction.RollbackAsync(cancellationToken);
            return Result.Success();
        }
        finally
        {
            operationLeaseExpiresAt = null;
            HasCatalogLock = false;
            await transaction.DisposeAsync();
            dbContext.ChangeTracker.Clear();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (operation is not null)
        {
            await operation.DisposeAsync();
            operation = null;
            HasCatalogLock = false;
        }
    }

    private async Task<Result<AgentRun>> AuthorizeAsync(
        Graph1McpCredentials credentials,
        CancellationToken cancellationToken,
        bool allowReady = false)
    {
        var runs = await dbContext.AgentRuns
            .FromSqlInterpolated($"SELECT * FROM agent_runs WHERE run_id = {credentials.RunId} FOR UPDATE")
            .ToArrayAsync(cancellationToken);
        var run = runs.SingleOrDefault();
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(credentials.Capability));
        if (run?.WorkerCapabilityHash is not { Length: 32 } storedHash
            || !CryptographicOperations.FixedTimeEquals(storedHash, hash))
        {
            return Result.Failure<AgentRun>(InvalidCapability);
        }

        var now = await DatabaseTimeAsync(cancellationToken);
        var statusAllowsStage = credentials.WorkerStage switch
        {
            "graph2" => run.Status == "candidates_confirmed",
            "graph1" => run.Status == "collecting_candidates"
                || allowReady && run.Status == "awaiting_candidate_confirmation",
            _ => false
        };
        if (!statusAllowsStage
            || run.WorkerLeaseId != credentials.LeaseId
            || run.WorkerFencingToken != credentials.FencingToken
            || run.WorkerLeaseExpiresAt is null || run.WorkerLeaseExpiresAt <= now)
        {
            return Result.Failure<AgentRun>(LeaseNotCurrent);
        }

        var session = await dbContext.PlanningSessions.AsNoTracking()
            .Include(item => item.Members)
            .SingleAsync(item => item.PlanningSessionId == run.PlanningSessionId, cancellationToken);
        var owners = await dbContext.Users
            .FromSqlInterpolated($"""SELECT * FROM "AspNetUsers" WHERE id = {session.OwnerAccountId} FOR SHARE""")
            .AsNoTracking().ToArrayAsync(cancellationToken);
        if (owners.SingleOrDefault()?.Status != "active"
            || !await GroupMembershipLock.AcquireAsync(dbContext, session.GroupId, cancellationToken))
        {
            return Result.Failure<AgentRun>(ContextChanged);
        }

        var current = await dbContext.GroupMemberships.AsNoTracking()
            .Where(item => item.GroupId == session.GroupId)
            .Select(item => item.AccountId).ToArrayAsync(cancellationToken);
        if (!current.Contains(session.OwnerAccountId)
            || !current.ToHashSet().SetEquals(session.Members.Select(item => item.AccountId)))
        {
            return Result.Failure<AgentRun>(ContextChanged);
        }

        if (run.WorkerLeaseExpiresAt <= await DatabaseTimeAsync(cancellationToken))
            return Result.Failure<AgentRun>(LeaseNotCurrent);

        return Result.Success(run);
    }

    private Task<DateTimeOffset> DatabaseTimeAsync(CancellationToken cancellationToken)
        => dbContext.Database.SqlQueryRaw<DateTimeOffset>("SELECT clock_timestamp() AS \"Value\"")
            .SingleAsync(cancellationToken);

    private static Error ErrorFor(string code, string message)
        => new($"https://ai-travel.example/problems/{code}", message, code);
}
