using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AITravelPlanner.Application.Graph1;
using Domain.Shared;
using Infrastructure.Persistence;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AITravelPlanner.Infrastructure.Graph1;

public sealed class Graph1RunContextReader(AppDbContext dbContext) : IGraph1RunContextReader
{
    private static readonly Error InvalidCapability = new(
        "https://ai-travel.example/problems/run-capability-invalid",
        "The run capability is missing or invalid.", "Forbidden");
    private static readonly Error LeaseNotCurrent = new(
        "https://ai-travel.example/problems/lease-not-current",
        "The worker lease is no longer current.", "Conflict");
    private static readonly Error MembershipRequired = new(
        "https://ai-travel.example/problems/group-membership-required",
        "The run owner is no longer a group member.", "Forbidden");
    private static readonly Error ContextChanged = new(
        "https://ai-travel.example/problems/planning-context-changed",
        "The planning group membership changed.", "Conflict");

    public async Task<Result<Graph1RunContext>> ReadAsync(
        Guid runId,
        string capability,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await ReadOnceAsync(runId, capability, cancellationToken);
            }
            catch (Exception exception) when (attempt < 2 && PostgresTransactionErrors.IsRetryableTransactionConflict(exception))
            {
                dbContext.ChangeTracker.Clear();
            }
        }
    }

    private async Task<Result<Graph1RunContext>> ReadOnceAsync(
        Guid runId,
        string capability,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.RepeatableRead, cancellationToken);
        var runs = await dbContext.AgentRuns
            .FromSqlInterpolated($"SELECT * FROM agent_runs WHERE run_id = {runId} FOR SHARE")
            .AsNoTracking().ToArrayAsync(cancellationToken);
        var run = runs.SingleOrDefault();
        var suppliedHash = SHA256.HashData(Encoding.UTF8.GetBytes(capability));
        if (run?.WorkerCapabilityHash is not { Length: 32 } storedHash
            || !CryptographicOperations.FixedTimeEquals(storedHash, suppliedHash))
        {
            return Result.Failure<Graph1RunContext>(InvalidCapability);
        }

        var databaseTime = await dbContext.Database
            .SqlQueryRaw<DateTimeOffset>("SELECT clock_timestamp() AS \"Value\"")
            .SingleAsync(cancellationToken);
        if (run.WorkerLeaseId is null || run.WorkerFencingToken < 1
            || run.WorkerLeaseExpiresAt is null || run.WorkerLeaseExpiresAt <= databaseTime)
        {
            return Result.Failure<Graph1RunContext>(LeaseNotCurrent);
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
            return Result.Failure<Graph1RunContext>(MembershipRequired);
        }

        var currentMembers = await dbContext.GroupMemberships.AsNoTracking()
            .Where(item => item.GroupId == session.GroupId)
            .Select(item => item.AccountId)
            .ToArrayAsync(cancellationToken);
        if (!currentMembers.Contains(session.OwnerAccountId))
            return Result.Failure<Graph1RunContext>(MembershipRequired);
        if (!currentMembers.ToHashSet().SetEquals(session.Members.Select(item => item.AccountId)))
            return Result.Failure<Graph1RunContext>(ContextChanged);

        databaseTime = await dbContext.Database
            .SqlQueryRaw<DateTimeOffset>("SELECT clock_timestamp() AS \"Value\"")
            .SingleAsync(cancellationToken);
        if (run.WorkerLeaseExpiresAt <= databaseTime)
            return Result.Failure<Graph1RunContext>(LeaseNotCurrent);

        var dates = JsonSerializer.Deserialize<DateOnly[]>(session.Dates.GetRawText())
            ?? throw new InvalidOperationException("The stored Graph 1 dates are invalid.");
        var response = new Graph1RunContext(
            dates.Select(date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToArray(),
            new Graph1DailyWindow(
                session.DailyStart.ToString("HH:mm", CultureInfo.InvariantCulture),
                session.DailyEnd.ToString("HH:mm", CultureInfo.InvariantCulture)));
        await transaction.CommitAsync(cancellationToken);
        return Result.Success(response);
    }
}
