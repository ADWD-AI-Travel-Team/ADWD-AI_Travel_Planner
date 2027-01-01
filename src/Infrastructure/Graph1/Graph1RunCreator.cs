using System.Data;
using System.Text.Json;
using AITravelPlanner.Application.Graph1;
using AITravelPlanner.Infrastructure.Observability;
using Domain.Entities;
using Domain.Shared;
using Infrastructure.Outbox;
using Infrastructure.Persistence;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AITravelPlanner.Infrastructure.Graph1;

public sealed class Graph1RunCreator(
    AppDbContext dbContext,
    IGraph1ActiveGroupReader groupReader,
    IGraph1StartingPlaceValidator startingPlaceValidator,
    Graph1CommitClock? commitClock = null) : IGraph1RunCreator
{
    private static readonly Error Unauthenticated = new(
        "https://ai-travel.example/problems/unauthenticated",
        "A valid enabled session is required.", "Authentication required");
    private static readonly Error MembershipRequired = new(
        "https://ai-travel.example/problems/group-membership-required",
        "An active group membership is required.", "Forbidden");
    private static readonly Error ContextChanged = new(
        "https://ai-travel.example/problems/planning-context-changed",
        "The planning group membership changed.", "Conflict");
    private static readonly Error KeyReused = new(
        "https://ai-travel.example/problems/idempotency-key-reused",
        "The idempotency key is bound to another request.", "Conflict");
    private static readonly Error DependencyUnavailable = new(
        "https://ai-travel.example/problems/provider-unavailable",
        "The Graph 1 dispatch deadline cannot be verified.", "Dependency unavailable");

    public async Task<Result<Graph1CreationResult>> CreateAsync(
        Guid accountId,
        Guid sessionId,
        Graph1CreateRequest request,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await CreateOnceAsync(accountId, sessionId, request, cancellationToken);
            }
            catch (Exception exception) when (attempt < 2 && PostgresTransactionErrors.IsRetryableTransactionConflict(exception))
            {
                dbContext.ChangeTracker.Clear();
            }
        }
    }

    private async Task<Result<Graph1CreationResult>> CreateOnceAsync(
        Guid accountId,
        Guid sessionId,
        Graph1CreateRequest request,
        CancellationToken cancellationToken)
    {
        await using (var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.RepeatableRead, cancellationToken))
        {
            try
            {
                var result = await CreateInTransactionAsync(accountId, sessionId, request, cancellationToken);
                if (result.IsFailure)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return result;
                }

                await dbContext.SaveChangesAsync(cancellationToken);
                var isCreated = result.Value.Disposition == Graph1CreationDisposition.Created;
                if (isCreated)
                    commitClock?.Arm();
                try
                {
                    await transaction.CommitAsync(cancellationToken);
                    if (isCreated)
                    {
                        using var telemetry = PlanningTelemetry.Start("run.accepted", result.Value.RunId);
                        telemetry.Complete("success");
                    }
                    if (isCreated && commitClock is not null)
                        return Result.Success(result.Value with { CommittedTimestamp = commitClock.TakeTimestamp() });
                }
                finally
                {
                    commitClock?.Reset();
                }
                return result;
            }
            catch (DbUpdateException exception) when (IsSubmissionConflict(exception))
            {
                await transaction.RollbackAsync(cancellationToken);
                dbContext.ChangeTracker.Clear();
            }
        }

        await using var replayTransaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.RepeatableRead, cancellationToken);
        var caller = await LockCallerAsync(accountId, sessionId, cancellationToken);
        if (caller is null)
            return Result.Failure<Graph1CreationResult>(Unauthenticated);

        var winner = await FindSessionAsync(accountId, request.IdempotencyKey, cancellationToken)
            ?? throw new InvalidOperationException("The concurrent Graph 1 submission is unavailable.");
        var replay = await ResolveReplayAsync(accountId, winner, request, cancellationToken);
        await replayTransaction.CommitAsync(cancellationToken);
        return replay;
    }

    private async Task<Result<Graph1CreationResult>> CreateInTransactionAsync(
        Guid accountId,
        Guid sessionId,
        Graph1CreateRequest request,
        CancellationToken cancellationToken)
    {
        var caller = await LockCallerAsync(accountId, sessionId, cancellationToken);
        if (caller is null)
            return Result.Failure<Graph1CreationResult>(Unauthenticated);

        var existing = await FindSessionAsync(accountId, request.IdempotencyKey, cancellationToken);
        if (existing is not null)
            return await ResolveReplayAsync(accountId, existing, request, cancellationToken);

        var tracking = await dbContext.Database
            .SqlQueryRaw<string>("SELECT current_setting('track_commit_timestamp') AS \"Value\"")
            .SingleAsync(cancellationToken);
        if (!string.Equals(tracking, "on", StringComparison.Ordinal))
            return Result.Failure<Graph1CreationResult>(DependencyUnavailable);

        if (caller.ActiveGroupId is null)
            return Result.Failure<Graph1CreationResult>(MembershipRequired);
        if (!await GroupMembershipLock.AcquireAsync(dbContext, caller.ActiveGroupId.Value, cancellationToken))
            return Result.Failure<Graph1CreationResult>(MembershipRequired);

        var context = await groupReader.ReadContextForCreationAsync(accountId, sessionId, cancellationToken);
        if (context.IsFailure)
            return Result.Failure<Graph1CreationResult>(context.Error);

        var placeValidation = await startingPlaceValidator.ValidateAsync(request.StartingPlaceId, cancellationToken);
        if (placeValidation.IsFailure)
            return Result.Failure<Graph1CreationResult>(placeValidation.Error);

        var session = new PlanningSession
        {
            OwnerAccountId = accountId,
            GroupId = context.Value.GroupId,
            Dates = JsonSerializer.SerializeToElement(request.Dates),
            DailyStart = request.DailyStart,
            DailyEnd = request.DailyEnd,
            StartingPlaceId = request.StartingPlaceId,
            ClientSubmissionId = request.IdempotencyKey,
            CreationFingerprint = JsonSerializer.Serialize(request.CreateFingerprint()),
            TotalBudgetVnd = context.Value.TotalBudgetVnd
        };
        foreach (var member in context.Value.Members)
        {
            session.Members.Add(new PlanningMember
            {
                PlanningSessionId = session.PlanningSessionId,
                AccountId = member.AccountId,
                TravelerAlias = member.TravelerAlias,
                CapVnd = member.CapVnd,
                ProfileSnapshot = JsonSerializer.SerializeToElement(new
                {
                    interests = member.Interests,
                    visitedPlaceIds = member.VisitedPlaceIds
                })
            });
        }

        var run = new AgentRun { PlanningSessionId = session.PlanningSessionId };
        var command = new PlanningRequestedIntegrationEvent(run.RunId, Guid.NewGuid());
        dbContext.PlanningSessions.Add(session);
        dbContext.AgentRuns.Add(run);
        dbContext.Graph1DispatchIntents.Add(new Graph1DispatchIntent
        {
            RunId = run.RunId,
            CommandId = command.Id
        });
        dbContext.OutboxMessages.Add(new OutboxMessage
        {
            Id = command.Id,
            Type = typeof(PlanningRequestedIntegrationEvent).AssemblyQualifiedName
                ?? throw new InvalidOperationException("The Graph 1 command type cannot be resolved."),
            PayLoad = JsonSerializer.Serialize(command)
        });
        return Result.Success(new Graph1CreationResult(run.RunId, Graph1CreationDisposition.Created));
    }

    private async Task<Session?> LockCallerAsync(Guid accountId, Guid sessionId, CancellationToken cancellationToken)
    {
        var sessions = await dbContext.Sessions
            .FromSqlInterpolated($"SELECT * FROM sessions WHERE id = {sessionId} FOR UPDATE")
            .AsNoTracking().ToArrayAsync(cancellationToken);
        var session = sessions.SingleOrDefault();
        if (session is null || session.AccountId != accountId || session.RevokedAt is not null
            || session.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            return null;
        }

        var users = await dbContext.Users
            .FromSqlInterpolated($"""SELECT * FROM "AspNetUsers" WHERE id = {accountId} FOR SHARE""")
            .AsNoTracking().ToArrayAsync(cancellationToken);
        return users.SingleOrDefault()?.Status == "active" ? session : null;
    }

    private Task<PlanningSession?> FindSessionAsync(Guid accountId, Guid key, CancellationToken cancellationToken)
        => dbContext.PlanningSessions.AsNoTracking()
            .Include(session => session.AgentRun)
            .Include(session => session.Members)
            .SingleOrDefaultAsync(session => session.OwnerAccountId == accountId
                && session.ClientSubmissionId == key, cancellationToken);

    private async Task<Result<Graph1CreationResult>> ResolveReplayAsync(
        Guid accountId,
        PlanningSession session,
        Graph1CreateRequest request,
        CancellationToken cancellationToken)
    {
        if (!await GroupMembershipLock.AcquireAsync(dbContext, session.GroupId, cancellationToken))
            return Result.Failure<Graph1CreationResult>(MembershipRequired);

        var currentMembers = await dbContext.GroupMemberships.AsNoTracking()
            .Where(member => member.GroupId == session.GroupId)
            .Select(member => member.AccountId)
            .ToArrayAsync(cancellationToken);
        if (!currentMembers.Contains(accountId))
            return Result.Failure<Graph1CreationResult>(MembershipRequired);
        if (!currentMembers.ToHashSet().SetEquals(session.Members.Select(member => member.AccountId)))
            return Result.Failure<Graph1CreationResult>(ContextChanged);

        var stored = JsonSerializer.Deserialize<Graph1RequestFingerprint>(session.CreationFingerprint)
            ?? throw new InvalidOperationException("The stored Graph 1 fingerprint is invalid.");
        if (stored != request.CreateFingerprint())
            return Result.Failure<Graph1CreationResult>(KeyReused);

        var run = session.AgentRun
            ?? throw new InvalidOperationException("The stored Graph 1 run is unavailable.");
        var disposition = run.Status switch
        {
            "collecting_candidates" => Graph1CreationDisposition.InProgressReplay,
            "awaiting_candidate_confirmation" or "candidates_confirmed" or "failed" or "limit_reached" =>
                Graph1CreationDisposition.TerminalReplay,
            _ => throw new InvalidOperationException("The stored Graph 1 run status is invalid.")
        };
        return Result.Success(new Graph1CreationResult(run.RunId, disposition));
    }

    private static bool IsSubmissionConflict(DbUpdateException exception)
        => exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "IX_planning_sessions_owner_account_id_client_submission_id"
        };

}
