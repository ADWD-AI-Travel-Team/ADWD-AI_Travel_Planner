using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AITravelPlanner.Application.Graph1;
using Domain.Shared;
using Infrastructure.Persistence;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AITravelPlanner.Infrastructure.Graph1;

public sealed class Graph1WorkerClaims(AppDbContext dbContext, IGraph1McpGuard guard) : IGraph1WorkerClaims
{
    private static readonly Error RunNotFound = new(
        "https://ai-travel.example/problems/internal-run-not-found",
        "The run or command is unavailable.", "Not found");
    private static readonly Error NotClaimable = new(
        "https://ai-travel.example/problems/command-not-claimable",
        "The command cannot be claimed.", "Conflict");
    private static readonly Error DependencyUnavailable = new(
        "https://ai-travel.example/problems/internal-dependency-unavailable",
        "The dispatch deadline cannot be verified.", "Dependency unavailable");
    private static readonly Error MembershipRequired = new(
        "https://ai-travel.example/problems/group-membership-required",
        "The run owner is no longer a group member.", "Forbidden");
    private static readonly Error ContextChanged = new(
        "https://ai-travel.example/problems/planning-context-changed",
        "The planning group membership changed.", "Conflict");

    public async Task<Result<DateTimeOffset>> RenewAsync(
        Graph1McpCredentials credentials, CancellationToken cancellationToken)
    {
        var authorization = await guard.BeginOperationAsync(credentials, cancellationToken);
        if (authorization.IsFailure)
            return Result.Failure<DateTimeOffset>(authorization.Error);

        DateTimeOffset expiresAt;
        try
        {
            var run = await dbContext.AgentRuns.SingleAsync(item => item.RunId == credentials.RunId, cancellationToken);
            var now = await dbContext.Database
                .SqlQueryRaw<DateTimeOffset>("SELECT clock_timestamp() AS \"Value\"")
                .SingleAsync(cancellationToken);
            var deadline = run.WorkerStartedAt?.AddSeconds(90)
                ?? throw new InvalidOperationException("The Graph 1 worker start time is unavailable.");
            expiresAt = now.AddSeconds(30) < deadline ? now.AddSeconds(30) : deadline;
            run.WorkerLeaseExpiresAt = expiresAt;
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await guard.CompleteOperationAsync(false, CancellationToken.None);
            throw;
        }

        var completion = await guard.CompleteOperationAsync(true, cancellationToken);
        return completion.IsSuccess
            ? Result.Success(expiresAt)
            : Result.Failure<DateTimeOffset>(completion.Error);
    }

    public async Task<Result<Graph1WorkerClaim>> ClaimAsync(
        Guid runId,
        Guid commandId,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await ClaimOnceAsync(runId, commandId, cancellationToken);
            }
            catch (Exception exception) when (attempt < 2 && PostgresTransactionErrors.IsRetryableTransactionConflict(exception))
            {
                dbContext.ChangeTracker.Clear();
            }
        }
    }

    public async Task<Result<Graph1WorkerClaim>> ClaimGraph2Async(
        Guid runId,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.RepeatableRead, cancellationToken);
        var runs = await dbContext.AgentRuns
            .FromSqlInterpolated($"SELECT * FROM agent_runs WHERE run_id = {runId} FOR UPDATE")
            .ToArrayAsync(cancellationToken);
        var run = runs.SingleOrDefault();
        if (run is null || run.Status != "candidates_confirmed" || run.ConfirmedSelection is null)
            return Result.Failure<Graph1WorkerClaim>(NotClaimable);

        var now = await dbContext.Database
            .SqlQueryRaw<DateTimeOffset>("SELECT clock_timestamp() AS \"Value\"")
            .SingleAsync(cancellationToken);
        if (run.WorkerLeaseId is not null && run.WorkerLeaseExpiresAt > now)
            return Result.Failure<Graph1WorkerClaim>(NotClaimable);

        var session = await dbContext.PlanningSessions.AsNoTracking()
            .Include(item => item.Members)
            .SingleAsync(item => item.PlanningSessionId == run.PlanningSessionId, cancellationToken);
        var owners = await dbContext.Users
            .FromSqlInterpolated($"""SELECT * FROM "AspNetUsers" WHERE id = {session.OwnerAccountId} FOR SHARE""")
            .AsNoTracking().ToArrayAsync(cancellationToken);
        if (owners.SingleOrDefault()?.Status != "active"
            || !await GroupMembershipLock.AcquireAsync(dbContext, session.GroupId, cancellationToken))
        {
            return Result.Failure<Graph1WorkerClaim>(MembershipRequired);
        }

        var currentMembers = await dbContext.GroupMemberships.AsNoTracking()
            .Where(item => item.GroupId == session.GroupId)
            .Select(item => item.AccountId)
            .ToArrayAsync(cancellationToken);
        if (!currentMembers.Contains(session.OwnerAccountId))
            return Result.Failure<Graph1WorkerClaim>(MembershipRequired);
        if (!currentMembers.ToHashSet().SetEquals(session.Members.Select(item => item.AccountId)))
            return Result.Failure<Graph1WorkerClaim>(ContextChanged);

        var capability = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        run.WorkerLeaseId = Guid.NewGuid();
        run.WorkerStartedAt = now;
        run.WorkerFencingToken = checked(run.WorkerFencingToken + 1);
        run.WorkerCapabilityHash = SHA256.HashData(Encoding.UTF8.GetBytes(capability));
        run.WorkerLeaseExpiresAt = now.AddSeconds(30);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result.Success(new Graph1WorkerClaim(
            run.WorkerLeaseId.Value,
            run.WorkerFencingToken.ToString(CultureInfo.InvariantCulture),
            run.WorkerLeaseExpiresAt.Value,
            capability));
    }

    private async Task<Result<Graph1WorkerClaim>> ClaimOnceAsync(
        Guid runId,
        Guid commandId,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.RepeatableRead, cancellationToken);
        var runs = await dbContext.AgentRuns
            .FromSqlInterpolated($"SELECT * FROM agent_runs WHERE run_id = {runId} FOR UPDATE")
            .ToArrayAsync(cancellationToken);
        var run = runs.SingleOrDefault();
        var intent = await dbContext.Graph1DispatchIntents.AsNoTracking()
            .SingleOrDefaultAsync(item => item.RunId == runId && item.CommandId == commandId, cancellationToken);
        if (run is null || intent is null)
            return Result.Failure<Graph1WorkerClaim>(RunNotFound);
        if (run.Status != "collecting_candidates" || run.WorkerLeaseId is not null)
            return Result.Failure<Graph1WorkerClaim>(NotClaimable);

        var session = await dbContext.PlanningSessions.AsNoTracking()
            .Include(item => item.Members)
            .SingleAsync(item => item.PlanningSessionId == run.PlanningSessionId, cancellationToken);
        var owners = await dbContext.Users
            .FromSqlInterpolated($"""SELECT * FROM "AspNetUsers" WHERE id = {session.OwnerAccountId} FOR SHARE""")
            .AsNoTracking().ToArrayAsync(cancellationToken);
        if (owners.SingleOrDefault()?.Status != "active"
            || !await GroupMembershipLock.AcquireAsync(dbContext, session.GroupId, cancellationToken))
        {
            return Result.Failure<Graph1WorkerClaim>(MembershipRequired);
        }

        var currentMembers = await dbContext.GroupMemberships.AsNoTracking()
            .Where(item => item.GroupId == session.GroupId)
            .Select(item => item.AccountId)
            .ToArrayAsync(cancellationToken);
        if (!currentMembers.Contains(session.OwnerAccountId))
            return Result.Failure<Graph1WorkerClaim>(MembershipRequired);
        if (!currentMembers.ToHashSet().SetEquals(session.Members.Select(item => item.AccountId)))
            return Result.Failure<Graph1WorkerClaim>(ContextChanged);

        var tracking = await dbContext.Database
            .SqlQueryRaw<string>("SELECT current_setting('track_commit_timestamp') AS \"Value\"")
            .SingleAsync(cancellationToken);
        if (!string.Equals(tracking, "on", StringComparison.Ordinal))
            return Result.Failure<Graph1WorkerClaim>(DependencyUnavailable);

        var committedAt = await dbContext.Database.SqlQuery<DateTimeOffset?>(
            $"""SELECT pg_xact_commit_timestamp(xmin) AS "Value" FROM graph1_dispatch_intents WHERE run_id = {runId}""")
            .SingleAsync(cancellationToken);
        var databaseTime = await dbContext.Database
            .SqlQueryRaw<DateTimeOffset>("SELECT clock_timestamp() AS \"Value\"")
            .SingleAsync(cancellationToken);
        if (committedAt is null || committedAt > databaseTime)
            return Result.Failure<Graph1WorkerClaim>(DependencyUnavailable);
        if (databaseTime >= committedAt.Value.AddMinutes(5))
        {
            run.Status = "failed";
            run.FailureCode = "candidate-dispatch-timeout";
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Result.Failure<Graph1WorkerClaim>(NotClaimable);
        }

        var capability = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        run.WorkerLeaseId = Guid.NewGuid();
        run.WorkerStartedAt = databaseTime;
        run.WorkerFencingToken = checked(run.WorkerFencingToken + 1);
        run.WorkerCapabilityHash = SHA256.HashData(Encoding.UTF8.GetBytes(capability));
        run.WorkerLeaseExpiresAt = databaseTime.AddSeconds(30);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result.Success(new Graph1WorkerClaim(
            run.WorkerLeaseId.Value,
            run.WorkerFencingToken.ToString(CultureInfo.InvariantCulture),
            run.WorkerLeaseExpiresAt.Value,
            capability));
    }
}
