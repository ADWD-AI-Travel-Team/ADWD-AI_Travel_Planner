using System.Data;
using System.Text.Json;
using System.Text.Json.Nodes;
using AITravelPlanner.Application.Graph1;
using Domain.Entities;
using Domain.Shared;
using Infrastructure.Outbox;
using Infrastructure.Persistence;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AITravelPlanner.Infrastructure.Graph1;

public sealed class Graph1RunAccess(AppDbContext dbContext) : IGraph1RunAccess
{
    public async Task<Result<JsonElement>> ListAsync(
        Guid accountId, Guid sessionId, CancellationToken cancellationToken)
    {
        var session = await dbContext.Sessions.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == sessionId, cancellationToken);
        if (session is null || session.AccountId != accountId || session.RevokedAt is not null
            || session.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            return Failure("unauthenticated", "A valid enabled session is required.");
        }

        var userStatus = await dbContext.Users.AsNoTracking()
            .Where(item => item.Id == accountId)
            .Select(item => item.Status)
            .SingleOrDefaultAsync(cancellationToken);
        if (userStatus != "active")
            return Failure("unauthenticated", "A valid enabled session is required.");

        var runs = await dbContext.PlanningSessions.AsNoTracking()
            .Where(item => item.OwnerAccountId == accountId
                && item.AgentRun != null
                && dbContext.GroupMemberships.Any(membership => membership.GroupId == item.GroupId
                    && membership.AccountId == accountId))
            .OrderByDescending(item => item.AgentRun!.StartedAt)
            .Take(100)
            .Select(item => new
            {
                runId = item.AgentRun!.RunId,
                status = item.AgentRun.Status,
                startedAt = item.AgentRun.StartedAt,
                failureCode = item.AgentRun.FailureCode,
                groupName = item.Group.Name,
                dates = item.Dates
            })
            .ToArrayAsync(cancellationToken);

        return Result.Success(JsonSerializer.SerializeToElement(new
        {
            items = runs,
            count = runs.Length
        }));
    }

    public Task<Result<JsonElement>> ReadAsync(
        Guid accountId, Guid sessionId, Guid runId, CancellationToken cancellationToken)
        => ExecuteAsync(accountId, sessionId, runId, null, cancellationToken);

    public Task<Result<JsonElement>> ConfirmAsync(
        Guid accountId, Guid sessionId, Guid runId, JsonElement confirmation, CancellationToken cancellationToken)
        => ExecuteAsync(accountId, sessionId, runId, confirmation, cancellationToken);

    private async Task<Result<JsonElement>> ExecuteAsync(
        Guid accountId, Guid sessionId, Guid runId, JsonElement? confirmation, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await ExecuteOnceAsync(accountId, sessionId, runId, confirmation, cancellationToken);
            }
            catch (Exception exception) when (attempt < 2 && PostgresTransactionErrors.IsRetryableTransactionConflict(exception))
            {
                dbContext.ChangeTracker.Clear();
            }
        }
    }

    private async Task<Result<JsonElement>> ExecuteOnceAsync(
        Guid accountId, Guid sessionId, Guid runId, JsonElement? confirmation, CancellationToken cancellationToken)
    {
        dbContext.ChangeTracker.Clear();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted, cancellationToken);
        var sessions = await dbContext.Sessions
            .FromSqlInterpolated($"SELECT * FROM sessions WHERE id = {sessionId} FOR SHARE")
            .AsNoTracking().ToArrayAsync(cancellationToken);
        var session = sessions.SingleOrDefault();
        if (session is null || session.AccountId != accountId || session.RevokedAt is not null
            || session.ExpiresAt <= DateTimeOffset.UtcNow)
            return Failure("unauthenticated", "A valid enabled session is required.");
        var users = await dbContext.Users
            .FromSqlInterpolated($"""SELECT * FROM "AspNetUsers" WHERE id = {accountId} FOR SHARE""")
            .AsNoTracking().ToArrayAsync(cancellationToken);
        if (users.SingleOrDefault()?.Status != "active")
            return Failure("unauthenticated", "A valid enabled session is required.");

        var runs = await dbContext.AgentRuns
            .FromSqlInterpolated($"SELECT * FROM agent_runs WHERE run_id = {runId} FOR UPDATE")
            .ToArrayAsync(cancellationToken);
        var run = runs.SingleOrDefault();
        if (run is null)
            return Failure("run-not-found", "The run is unavailable.");
        var planning = await dbContext.PlanningSessions.AsNoTracking().Include(item => item.Members)
            .SingleAsync(item => item.PlanningSessionId == run.PlanningSessionId, cancellationToken);
        if (planning.OwnerAccountId != accountId)
            return Failure("run-not-found", "The run is unavailable.");
        if (!await GroupMembershipLock.AcquireAsync(dbContext, planning.GroupId, cancellationToken))
            return Failure("group-membership-required", "The run owner is no longer a group member.");
        var current = await dbContext.GroupMemberships.AsNoTracking().Where(item => item.GroupId == planning.GroupId)
            .Select(item => item.AccountId).ToArrayAsync(cancellationToken);
        if (!current.Contains(accountId))
            return Failure("group-membership-required", "The run owner is no longer a group member.");
        if (!current.ToHashSet().SetEquals(planning.Members.Select(item => item.AccountId)))
            return Failure("planning-context-changed", "The planning group membership changed.");

        if (confirmation is { } input)
        {
            if (run.Status == "candidates_confirmed")
                return Failure("candidate-confirmation-already-recorded", "The candidate selection was already recorded.");
            if (run.Status != "awaiting_candidate_confirmation" || run.Candidates is null
                || run.CandidateMenuSnapshot is null || run.CandidateCatalogSnapshot is null
                || run.CandidateProposalVersion is null || run.StagedProposalVersion != run.CandidateProposalVersion)
                return Failure("candidate-proposal-not-ready", "The candidate proposal is not ready.");
            if (!TryValidateConfirmation(input, run.Candidates.Value))
                return Failure("invalid-candidate-confirmation", "The candidate selection is invalid.");

            run.ConfirmedSelection = input.Clone();
            run.Status = "candidates_confirmed";
            // Confirmation ends Graph 1 authority. Graph 2 claims a fresh lease
            // after consuming the outbox event.
            run.WorkerLeaseId = null;
            run.WorkerStartedAt = null;
            run.WorkerLeaseExpiresAt = null;
            run.WorkerCapabilityHash = null;
            var placesConfirmed = new PlacesConfirmedIntegrationEvent(runId);
            dbContext.OutboxMessages.Add(new OutboxMessage
            {
                Id = placesConfirmed.Id,
                Type = typeof(PlacesConfirmedIntegrationEvent).AssemblyQualifiedName
                    ?? throw new InvalidOperationException("The places-confirmed event type cannot be resolved."),
                PayLoad = JsonSerializer.Serialize(placesConfirmed)
            });
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Result.Success(JsonSerializer.SerializeToElement(new
            {
                runId,
                status = run.Status,
                confirmation = run.ConfirmedSelection
            }));
        }

        var output = BuildView(run);
        await transaction.CommitAsync(cancellationToken);
        return Result.Success(output);
    }

    private static bool TryValidateConfirmation(JsonElement confirmation, JsonElement proposal)
    {
        if (confirmation.ValueKind != JsonValueKind.Object)
            return false;
        var properties = confirmation.EnumerateObject().Select(property => property.Name).ToArray();
        if (properties.Length != 2 || properties.Distinct(StringComparer.Ordinal).Count() != 2
            || !confirmation.TryGetProperty("selectedPlaceIds", out var selected)
            || !confirmation.TryGetProperty("pinnedPlaceIds", out var pinned)
            || selected.ValueKind != JsonValueKind.Array || pinned.ValueKind != JsonValueKind.Array
            || selected.GetArrayLength() is < 1 or > 12)
            return false;
        var allowed = proposal.GetProperty("candidates").EnumerateArray()
            .Select(item => item.GetProperty("placeId").GetString()!).ToHashSet(StringComparer.Ordinal);
        var selectedIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in selected.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || item.GetString() is not { } id
                || !allowed.Contains(id) || !selectedIds.Add(id))
                return false;
        }
        var pinnedIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in pinned.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || item.GetString() is not { } id
                || !selectedIds.Contains(id) || !pinnedIds.Add(id))
                return false;
        }
        return true;
    }

    private static JsonElement BuildView(AgentRun run)
    {
        var output = new JsonObject
        {
            ["runId"] = run.RunId.ToString("D"),
            ["status"] = run.Status,
            ["repairCount"] = run.RepairRoundCount,
            ["warning"] = run.Status == "limit_reached" ? run.FailureCode : null
        };
        if (run.Status is "awaiting_candidate_confirmation" or "candidates_confirmed")
        {
            var proposal = run.Candidates ?? throw new InvalidOperationException("The candidate proposal is unavailable.");
            var catalog = run.CandidateCatalogSnapshot ?? throw new InvalidOperationException("The catalog snapshot is unavailable.");
            var menus = run.CandidateMenuSnapshot ?? throw new InvalidOperationException("The menu snapshot is unavailable.");
            var byId = catalog.EnumerateArray().ToDictionary(item => item.GetProperty("placeId").GetString()!, StringComparer.Ordinal);
            var menusById = menus.GetProperty("places").EnumerateArray()
                .ToDictionary(item => item.GetProperty("placeId").GetString()!, StringComparer.Ordinal);
            var candidates = new JsonArray();
            foreach (var candidate in proposal.GetProperty("candidates").EnumerateArray())
            {
                var id = candidate.GetProperty("placeId").GetString()!;
                var entry = JsonNode.Parse(byId[id].GetRawText())!.AsObject();
                var orderedScores = candidate.GetProperty("scores").EnumerateArray()
                    .OrderBy(item => item.GetProperty("travelerAlias").GetString(), StringComparer.Ordinal).ToArray();
                entry["scores"] = JsonSerializer.SerializeToNode(orderedScores);
                entry["menuItems"] = JsonNode.Parse(menusById[id].GetProperty("items").GetRawText());
                candidates.Add(entry);
            }
            output["candidates"] = candidates;
            output["dayFramework"] = JsonSerializer.SerializeToNode(
                proposal.GetProperty("dayFramework").EnumerateArray()
                    .OrderBy(item => item.GetProperty("date").GetString(), StringComparer.Ordinal).ToArray());
            if (run.Status == "candidates_confirmed")
                output["confirmation"] = JsonNode.Parse((run.ConfirmedSelection
                    ?? throw new InvalidOperationException("The confirmation is unavailable.")).GetRawText());
        }
        else if (run.Status == "failed")
        {
            output["error"] = new JsonObject
            {
                ["code"] = run.FailureCode ?? throw new InvalidOperationException("The run failure code is unavailable.")
            };
        }
        else if (run.Status != "collecting_candidates" && run.Status != "limit_reached")
        {
            throw new InvalidOperationException("The run status is unsupported.");
        }
        return JsonSerializer.SerializeToElement(output);
    }

    private static Result<JsonElement> Failure(string code, string message)
        => Result.Failure<JsonElement>(new Error($"https://ai-travel.example/problems/{code}", message, code));
}
