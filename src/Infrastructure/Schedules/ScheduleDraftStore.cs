using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Application.Abstractions.Storage;
using AITravelPlanner.Application.Schedules;
using AITravelPlanner.Infrastructure.Graph1;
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
    // ScheduleSave reads persisted revisions with camelCase-only options.
    private static readonly JsonSerializerOptions DaysJsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<ScheduleDraftRead?> ReadAsync(
        Guid accountId,
        Guid sessionId,
        Guid scheduleId,
        CancellationToken cancellationToken)
    {
        if (!await IsOwnerAsync(accountId, sessionId, cancellationToken))
            return null;

        var schedule = await dbContext.Schedules.AsNoTracking()
            .SingleOrDefaultAsync(item => item.ScheduleId == scheduleId
                && item.ArchivedAt == null, cancellationToken);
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

    public async Task<ScheduleContextRead?> ReadContextAsync(
        Guid accountId,
        Guid sessionId,
        Guid scheduleId,
        CancellationToken cancellationToken)
    {
        if (!await IsOwnerAsync(accountId, sessionId, cancellationToken))
            return null;

        var schedule = await dbContext.Schedules.AsNoTracking()
            .SingleOrDefaultAsync(item => item.ScheduleId == scheduleId
                && item.ArchivedAt == null, cancellationToken);
        if (schedule is null)
            return null;
        var plan = await dbContext.PlanningSessions.AsNoTracking()
            .Include(item => item.Group)
            .Include(item => item.Members).ThenInclude(member => member.User)
            .SingleOrDefaultAsync(item => item.PlanningSessionId == schedule.PlanningSessionId, cancellationToken);
        if (plan is null || plan.OwnerAccountId != accountId)
            return null;

        return new ScheduleContextRead(
            scheduleId,
            plan.CreationMode,
            plan.GroupId,
            plan.Group.Name,
            plan.TotalBudgetVnd,
            plan.Dates.EnumerateArray().Select(item => item.GetString() ?? string.Empty).ToArray(),
            plan.DailyStart,
            plan.DailyEnd,
            plan.StartingPlaceId,
            plan.Members
                .OrderBy(member => member.AccountId)
                .Select(member => new ScheduleContextMember(
                    member.TravelerAlias,
                    member.AccountId,
                    member.User.DisplayName ?? string.Empty,
                    member.CapVnd,
                    member.AccountId == accountId))
                .ToArray());
    }

    public async Task<PlannerListRead?> ListAsync(
        Guid accountId,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        if (!await IsOwnerAsync(accountId, sessionId, cancellationToken))
            return null;

        var activeGroupId = await dbContext.Sessions.AsNoTracking()
            .Where(item => item.Id == sessionId)
            .Select(item => item.ActiveGroupId)
            .SingleAsync(cancellationToken);

        var rows = await (
                from schedule in dbContext.Schedules.AsNoTracking()
                join plan in dbContext.PlanningSessions.AsNoTracking()
                    on schedule.PlanningSessionId equals plan.PlanningSessionId
                join travelGroup in dbContext.Groups.AsNoTracking()
                    on plan.GroupId equals travelGroup.GroupId
                where dbContext.GroupMemberships.Any(membership =>
                        membership.GroupId == plan.GroupId && membership.AccountId == accountId)
                    && (schedule.SavedRevision != null
                        || (plan.OwnerAccountId == accountId && schedule.ArchivedAt == null))
                orderby plan.OpenedAt descending
                select new
                {
                    schedule.ScheduleId,
                    plan.CreationMode,
                    plan.GroupId,
                    travelGroup.Name,
                    schedule.CurrentRevision,
                    schedule.SavedRevision,
                    plan.OwnerAccountId,
                    plan.OpenedAt,
                    plan.Dates,
                    Days = dbContext.ScheduleRevisions
                        .Where(revision => revision.ScheduleId == schedule.ScheduleId
                            && revision.Revision == (schedule.SavedRevision ?? schedule.CurrentRevision))
                        .Select(revision => revision.Days)
                        .FirstOrDefault()
                })
            .Take(100)
            .ToArrayAsync(cancellationToken);

        var items = rows.Select(row =>
        {
            var (dayCount, stopCount) = SummarizeDays(row.Days);
            return new PlannerListItem(
                row.ScheduleId,
                row.CreationMode,
                row.GroupId,
                row.Name,
                row.SavedRevision ?? row.CurrentRevision,
                row.SavedRevision,
                row.SavedRevision != null,
                row.OwnerAccountId == accountId,
                row.SavedRevision != null && row.SavedRevision != row.CurrentRevision,
                row.OpenedAt,
                row.Dates.EnumerateArray().Select(item => item.GetString() ?? string.Empty).ToArray(),
                dayCount,
                stopCount);
        }).ToArray();

        return new PlannerListRead(items, activeGroupId);
    }

    private static (int DayCount, int StopCount) SummarizeDays(string? daysJson)
    {
        if (string.IsNullOrWhiteSpace(daysJson))
            return (0, 0);
        try
        {
            using var document = JsonDocument.Parse(daysJson);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
                return (0, 0);
            var days = document.RootElement.GetArrayLength();
            var stops = document.RootElement.EnumerateArray()
                .Sum(day => day.ValueKind == JsonValueKind.Object
                    && day.TryGetProperty("stops", out var list)
                    && list.ValueKind == JsonValueKind.Array
                        ? list.GetArrayLength()
                        : 0);
            return (days, stops);
        }
        catch (JsonException)
        {
            return (0, 0);
        }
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

        var daysJson = JsonSerializer.Serialize(days, DaysJsonOptions);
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

    public async Task<ScheduleDraftWrite> CreateManualAsync(
        Guid accountId,
        Guid sessionId,
        ManualDraftCreateRequest request,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var session = await dbContext.Sessions
            .FromSqlInterpolated($"SELECT * FROM sessions WHERE id = {sessionId} FOR SHARE")
            .AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (session is null || session.AccountId != accountId
            || session.RevokedAt is not null || session.ExpiresAt <= DateTimeOffset.UtcNow)
            return new ScheduleDraftWrite(null, 401, "unauthenticated",
                "A valid enabled session is required.", null);
        var userStatus = await dbContext.Users.AsNoTracking()
            .Where(item => item.Id == accountId).Select(item => item.Status)
            .SingleOrDefaultAsync(cancellationToken);
        if (userStatus != "active")
            return new ScheduleDraftWrite(null, 401, "unauthenticated",
                "A valid enabled session is required.", null);

        if (request.StartingPlaceId is { } startingPlaceId
            && !await dbContext.Places.AsNoTracking().AnyAsync(
                item => item.DeletedAt == null && item.PublicationState == "published"
                    && item.SourcePlaceId == startingPlaceId, cancellationToken))
        {
            return new ScheduleDraftWrite(null, 400, "invalid-draft-request",
                "The starting point is not a supported place.", null);
        }

        if (!await Graph1GroupLock.AcquireAsync(dbContext, request.GroupId, cancellationToken))
            return new ScheduleDraftWrite(null, 404, "group-not-found", "The group is unavailable.", null);
        var group = await dbContext.Groups.AsNoTracking()
            .Include(item => item.Memberships)
            .SingleOrDefaultAsync(item => item.GroupId == request.GroupId, cancellationToken);
        var memberships = group?.Memberships.OrderBy(item => item.AccountId).ToArray() ?? [];
        if (group is null || !memberships.Any(item => item.AccountId == accountId))
            return new ScheduleDraftWrite(null, 404, "group-not-found", "The group is unavailable.", null);
        if (group.TotalBudgetVnd is null || memberships.Any(item => item.CapVnd is null))
            return new ScheduleDraftWrite(null, 422, "budget-not-configured",
                "The group total and every member cap must be configured before planning.", null);

        var plan = new PlanningSession
        {
            PlanningSessionId = Guid.NewGuid(),
            CreationMode = "manual",
            OwnerAccountId = accountId,
            GroupId = group.GroupId,
            ClientSubmissionId = Guid.NewGuid(),
            StartingPlaceId = request.StartingPlaceId ?? string.Empty,
            DailyStart = request.DailyStart,
            DailyEnd = request.DailyEnd,
            Dates = JsonSerializer.SerializeToElement(request.Dates),
            CreationFingerprint = Convert.ToHexStringLower(
                SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request)))),
            TotalBudgetVnd = group.TotalBudgetVnd
        };
        for (var index = 0; index < memberships.Length; index++)
        {
            plan.Members.Add(new PlanningMember
            {
                PlanningSessionId = plan.PlanningSessionId,
                AccountId = memberships[index].AccountId,
                TravelerAlias = $"traveler-{index + 1}",
                CapVnd = memberships[index].CapVnd
            });
        }

        const string emptyDays = "[]";
        var schedule = new Schedule { PlanningSessionId = plan.PlanningSessionId };
        dbContext.PlanningSessions.Add(plan);
        dbContext.Schedules.Add(schedule);
        dbContext.ScheduleRevisions.Add(new ScheduleRevision
        {
            ScheduleId = schedule.ScheduleId,
            Revision = 1,
            Days = emptyDays,
            RemovedPinnedPlaceIds = emptyDays,
            ContentHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(emptyDays))),
            EditedByAccountId = accountId
        });
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new ScheduleDraftWrite(
            new ScheduleDraftRead(schedule.ScheduleId, 1, null, emptyDays, emptyDays),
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
            .SingleOrDefaultAsync(item => item.ScheduleId == scheduleId
                && item.ArchivedAt == null, cancellationToken);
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
        var daysJson = JsonSerializer.Serialize(days, DaysJsonOptions);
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
