using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Application.Abstractions.Storage;
using AITravelPlanner.Application.Schedules;
using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AITravelPlanner.Infrastructure.Schedules;

/// <summary>
/// F5 private draft: reads the owner's draft and persists the owner's edits as a
/// new immutable revision. Nothing here makes a schedule group-visible; only
/// Save does, after validation.
/// </summary>
public sealed class ScheduleDraftStore(AppDbContext dbContext) : IScheduleDraftStore
{
    public async Task<ScheduleDraftRead?> ReadAsync(
        Guid accountId,
        Guid sessionId,
        Guid scheduleId,
        CancellationToken cancellationToken)
    {
        if (!await IsOwnerAsync(accountId, sessionId, cancellationToken))
            return null;

        var schedule = await dbContext.Schedules.AsNoTracking()
            .SingleOrDefaultAsync(item => item.ScheduleId == scheduleId, cancellationToken);
        if (schedule is null)
            return null;
        var owner = await dbContext.PlanningSessions.AsNoTracking()
            .Where(item => item.PlanningSessionId == schedule.PlanningSessionId)
            .Select(item => item.OwnerAccountId)
            .SingleAsync(cancellationToken);
        if (owner != accountId)
            return null;

        var revision = await dbContext.ScheduleRevisions.AsNoTracking()
            .SingleAsync(item => item.ScheduleId == scheduleId && item.Revision == schedule.CurrentRevision,
                cancellationToken);
        return new ScheduleDraftRead(
            scheduleId,
            revision.Revision,
            schedule.SavedRevision,
            revision.Days,
            revision.RemovedPinnedPlaceIds);
    }

    public async Task<ScheduleDraftWrite> CreateAsync(
        Guid accountId,
        Guid sessionId,
        Guid runId,
        IReadOnlyList<SaveDay> days,
        CancellationToken cancellationToken)
    {
        if (!await IsOwnerAsync(accountId, sessionId, cancellationToken))
            return new ScheduleDraftWrite(null, 401, "unauthenticated", "A valid enabled session is required.", null);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var run = (await dbContext.AgentRuns
            .FromSqlInterpolated($"SELECT * FROM agent_runs WHERE run_id = {runId} FOR UPDATE")
            .ToArrayAsync(cancellationToken)).SingleOrDefault();
        if (run is null)
            return new ScheduleDraftWrite(null, 404, "run-not-found", "The run is unavailable.", null);

        var planning = await dbContext.PlanningSessions.AsNoTracking()
            .SingleAsync(item => item.PlanningSessionId == run.PlanningSessionId, cancellationToken);
        if (planning.OwnerAccountId != accountId)
            return new ScheduleDraftWrite(null, 403, "not-schedule-owner", "Only the planning owner can bind the draft.", null);
        if (run.Status != "candidates_confirmed")
            return new ScheduleDraftWrite(null, 409, "draft-not-ready", "The run has no reviewable draft.", null);

        var existing = await dbContext.Schedules
            .SingleOrDefaultAsync(item => item.PlanningSessionId == planning.PlanningSessionId, cancellationToken);
        if (existing is not null)
        {
            var revision = await dbContext.ScheduleRevisions.AsNoTracking()
                .SingleAsync(item => item.ScheduleId == existing.ScheduleId
                    && item.Revision == existing.CurrentRevision, cancellationToken);
            return new ScheduleDraftWrite(
                new ScheduleDraftRead(existing.ScheduleId, revision.Revision, existing.SavedRevision,
                    revision.Days, revision.RemovedPinnedPlaceIds),
                200, null, null, revision.Revision);
        }

        var daysJson = JsonSerializer.Serialize(days);
        var schedule = new Schedule { PlanningSessionId = planning.PlanningSessionId };
        dbContext.Schedules.Add(schedule);
        dbContext.ScheduleRevisions.Add(new ScheduleRevision
        {
            ScheduleId = schedule.ScheduleId,
            Revision = 1,
            Days = daysJson,
            RemovedPinnedPlaceIds = "[]",
            ContentHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(daysJson))),
            EditedByAccountId = accountId
        });
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new ScheduleDraftWrite(
            new ScheduleDraftRead(schedule.ScheduleId, 1, null, daysJson, "[]"),
            201, null, null, 1);
    }

    public async Task<ScheduleDraftWrite> UpdateAsync(
        Guid accountId,
        Guid sessionId,
        Guid scheduleId,
        long expectedRevision,
        IReadOnlyList<SaveDay> days,
        CancellationToken cancellationToken)
    {
        if (!await IsOwnerAsync(accountId, sessionId, cancellationToken))
            return new ScheduleDraftWrite(null, 403, "not-schedule-owner", "You cannot edit another member's draft.", null);

        var schedule = await dbContext.Schedules
            .SingleOrDefaultAsync(item => item.ScheduleId == scheduleId, cancellationToken);
        if (schedule is null)
            return new ScheduleDraftWrite(null, 404, "schedule-not-found", "The schedule is unavailable.", null);
        var owner = await dbContext.PlanningSessions.AsNoTracking()
            .Where(item => item.PlanningSessionId == schedule.PlanningSessionId)
            .Select(item => item.OwnerAccountId)
            .SingleAsync(cancellationToken);
        if (owner != accountId)
            return new ScheduleDraftWrite(null, 403, "not-schedule-owner", "You cannot edit another member's draft.", null);
        if (schedule.SavedRevision == schedule.CurrentRevision)
            return new ScheduleDraftWrite(null, 409, "draft-already-saved", "The schedule is already saved.", schedule.CurrentRevision);
        if (schedule.CurrentRevision != expectedRevision)
            return new ScheduleDraftWrite(null, 409, "revision-conflict", "The schedule changed. Reload it.", schedule.CurrentRevision);

        var previous = await dbContext.ScheduleRevisions.AsNoTracking()
            .SingleAsync(item => item.ScheduleId == scheduleId && item.Revision == expectedRevision,
                cancellationToken);
        var daysJson = JsonSerializer.Serialize(days);
        var next = expectedRevision + 1;
        dbContext.ScheduleRevisions.Add(new ScheduleRevision
        {
            ScheduleId = scheduleId,
            Revision = next,
            Days = daysJson,
            RemovedPinnedPlaceIds = previous.RemovedPinnedPlaceIds,
            ContentHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(daysJson))),
            EditedByAccountId = accountId
        });
        schedule.CurrentRevision = next;
        schedule.UpdatedAt = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        return new ScheduleDraftWrite(
            new ScheduleDraftRead(scheduleId, next, schedule.SavedRevision, daysJson, previous.RemovedPinnedPlaceIds),
            200, null, null, next);
    }

    private async Task<bool> IsOwnerAsync(
        Guid accountId, Guid sessionId, CancellationToken cancellationToken)
    {
        var session = await dbContext.Sessions.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == sessionId, cancellationToken);
        if (session is null || session.AccountId != accountId
            || session.RevokedAt is not null || session.ExpiresAt <= DateTimeOffset.UtcNow)
            return false;
        var status = await dbContext.Users.AsNoTracking()
            .Where(item => item.Id == accountId).Select(item => item.Status)
            .SingleOrDefaultAsync(cancellationToken);
        return status == "active";
    }
}
