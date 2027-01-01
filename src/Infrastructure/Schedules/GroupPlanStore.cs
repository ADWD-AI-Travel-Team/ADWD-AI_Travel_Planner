using System.Text.Json;
using Application.Abstractions.Storage;
using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Schedules;

/// <summary>
/// Group-level saved schedule listing, pinning and owner-only soft archival of
/// never-saved private drafts. Saved plans are immutable evidence and are never
/// deleted; unpinning only changes which plan a group points to.
/// </summary>
public sealed class GroupPlanStore(AppDbContext dbContext) : IGroupPlanStore
{
    public async Task<GroupPlanListOutcome?> ListSavedPlansAsync(
        Guid accountId,
        Guid groupId,
        CancellationToken cancellationToken)
    {
        var group = await dbContext.Groups.AsNoTracking()
            .Where(item => item.GroupId == groupId)
            .Select(item => new { item.GroupId, item.Name, item.Revision, item.PinnedScheduleId })
            .SingleOrDefaultAsync(cancellationToken);
        if (group is null)
            return null;

        if (!await IsMemberAsync(accountId, groupId, cancellationToken))
            return new GroupPlanListOutcome(403, "not-a-group-member",
                "You do not have permission to view plans for this group.", null);

        var rows = await (
                from schedule in dbContext.Schedules.AsNoTracking()
                join plan in dbContext.PlanningSessions.AsNoTracking()
                    on schedule.PlanningSessionId equals plan.PlanningSessionId
                join owner in dbContext.Users.AsNoTracking()
                    on plan.OwnerAccountId equals owner.Id
                where plan.GroupId == groupId
                    && schedule.SavedRevision != null
                    && schedule.ArchivedAt == null
                orderby plan.OpenedAt descending
                select new
                {
                    schedule.ScheduleId,
                    plan.OwnerAccountId,
                    owner.DisplayName,
                    plan.CreationMode,
                    plan.OpenedAt,
                    plan.Dates,
                    schedule.CurrentRevision,
                    schedule.SavedRevision,
                    Days = dbContext.ScheduleRevisions
                        .Where(revision => revision.ScheduleId == schedule.ScheduleId
                            && revision.Revision == schedule.SavedRevision)
                        .Select(revision => revision.Days)
                        .FirstOrDefault(),
                    SavedAt = dbContext.ScheduleRevisions
                        .Where(revision => revision.ScheduleId == schedule.ScheduleId
                            && revision.Revision == schedule.SavedRevision)
                        .Select(revision => revision.SavedAt)
                        .FirstOrDefault()
                })
            .ToListAsync(cancellationToken);

        var items = rows.Select(row =>
        {
            var (dayCount, stopCount) = SummarizeDays(row.Days);
            return new GroupSavedPlanItem(
                row.ScheduleId,
                row.OwnerAccountId,
                row.DisplayName,
                group.Name,
                row.CreationMode,
                row.Dates.EnumerateArray().Select(value => value.GetString() ?? string.Empty).ToArray(),
                dayCount,
                stopCount,
                row.SavedRevision!.Value,
                row.SavedAt,
                row.SavedRevision != row.CurrentRevision,
                group.PinnedScheduleId == row.ScheduleId);
        }).ToArray();

        return new GroupPlanListOutcome(200, null, null,
            new GroupPlanListRead(group.GroupId, group.Revision, group.PinnedScheduleId, items));
    }

    public async Task<GroupPlanPinOutcome> PinPlanAsync(
        Guid accountId,
        Guid groupId,
        Guid? scheduleId,
        long expectedGroupRevision,
        CancellationToken cancellationToken)
    {
        var group = await dbContext.Groups.AsNoTracking()
            .Where(item => item.GroupId == groupId)
            .Select(item => new { item.GroupId, item.Revision, item.PinnedScheduleId })
            .SingleOrDefaultAsync(cancellationToken);
        if (group is null)
            return new GroupPlanPinOutcome(404, "group-not-found", "The group is unavailable.", null);

        if (!await IsMemberAsync(accountId, groupId, cancellationToken))
            return new GroupPlanPinOutcome(403, "not-a-group-member",
                "You do not have permission to pin plans for this group.", null);

        if (scheduleId is not null && !await IsSavedGroupPlanAsync(groupId, scheduleId.Value, cancellationToken))
            return new GroupPlanPinOutcome(404, "plan-not-found", "The saved plan is unavailable.", null);

        if (group.PinnedScheduleId == scheduleId)
            return new GroupPlanPinOutcome(200, null, null,
                new GroupPlanPinRead(groupId, group.Revision, group.PinnedScheduleId, true));

        if (expectedGroupRevision != group.Revision)
            return new GroupPlanPinOutcome(409, "stale-revision",
                "The group changed while you were choosing a plan.",
                null, group.Revision, group.PinnedScheduleId);

        var now = DateTimeOffset.UtcNow;
        var updated = await dbContext.Groups
            .Where(item => item.GroupId == groupId && item.Revision == expectedGroupRevision)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(item => item.PinnedScheduleId, scheduleId)
                .SetProperty(item => item.PinnedByAccountId, scheduleId is null ? null : accountId)
                .SetProperty(item => item.PinnedAt, scheduleId is null ? null : now)
                .SetProperty(item => item.Revision, item => item.Revision + 1),
                cancellationToken);

        if (updated != 1)
        {
            var latest = await dbContext.Groups.AsNoTracking()
                .Where(item => item.GroupId == groupId)
                .Select(item => new { item.Revision, item.PinnedScheduleId })
                .SingleAsync(cancellationToken);
            return new GroupPlanPinOutcome(409, "stale-revision",
                "The group changed while you were choosing a plan.",
                null, latest.Revision, latest.PinnedScheduleId);
        }

        return new GroupPlanPinOutcome(200, null, null,
            new GroupPlanPinRead(groupId, expectedGroupRevision + 1, scheduleId, false));
    }

    public async Task<GroupPlanArchiveOutcome> ArchivePrivateDraftAsync(
        Guid accountId,
        Guid sessionId,
        Guid scheduleId,
        CancellationToken cancellationToken)
    {
        var draft = await (
                from schedule in dbContext.Schedules
                join plan in dbContext.PlanningSessions
                    on schedule.PlanningSessionId equals plan.PlanningSessionId
                where schedule.ScheduleId == scheduleId
                select new { schedule, plan })
            .SingleOrDefaultAsync(cancellationToken);
        if (draft is null)
            return new GroupPlanArchiveOutcome(404, "draft-not-found", "The draft is unavailable.");

        if (draft.plan.OwnerAccountId != accountId)
            return new GroupPlanArchiveOutcome(403, "not-draft-owner",
                "Only the draft owner can discard this draft.");

        var session = await dbContext.Sessions.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == sessionId, cancellationToken);
        if (session is null || session.AccountId != accountId
            || session.RevokedAt is not null || session.ExpiresAt <= DateTimeOffset.UtcNow)
            return new GroupPlanArchiveOutcome(401, "unauthenticated",
                "A valid enabled session is required.");

        if (draft.schedule.SavedRevision is not null)
            return new GroupPlanArchiveOutcome(409, "schedule-already-saved",
                "A saved group plan cannot be discarded; change the pinned plan instead.");

        if (draft.schedule.ArchivedAt is null)
        {
            var now = DateTimeOffset.UtcNow;
            var archived = await dbContext.Schedules
                .Where(item => item.ScheduleId == scheduleId && item.SavedRevision == null && item.ArchivedAt == null)
                .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.ArchivedAt, now), cancellationToken);
            if (archived == 0 && await dbContext.Schedules.AnyAsync(
                item => item.ScheduleId == scheduleId && item.SavedRevision != null, cancellationToken))
                return new GroupPlanArchiveOutcome(409, "schedule-already-saved",
                    "A saved group plan cannot be discarded; change the pinned plan instead.");
        }

        return new GroupPlanArchiveOutcome(204, null, null);
    }

    private async Task<bool> IsMemberAsync(
        Guid accountId, Guid groupId, CancellationToken cancellationToken)
        => await dbContext.GroupMemberships.AsNoTracking()
            .AnyAsync(item => item.GroupId == groupId && item.AccountId == accountId,
                cancellationToken);

    private async Task<bool> IsSavedGroupPlanAsync(
        Guid groupId, Guid scheduleId, CancellationToken cancellationToken)
        => await (
                from schedule in dbContext.Schedules.AsNoTracking()
                join plan in dbContext.PlanningSessions.AsNoTracking()
                    on schedule.PlanningSessionId equals plan.PlanningSessionId
                where schedule.ScheduleId == scheduleId
                    && plan.GroupId == groupId
                    && schedule.SavedRevision != null
                    && schedule.ArchivedAt == null
                select schedule.ScheduleId)
            .AnyAsync(cancellationToken);

    private static (int DayCount, int StopCount) SummarizeDays(string? daysJson)
    {
        if (string.IsNullOrWhiteSpace(daysJson))
            return (0, 0);
        try
        {
            using var document = JsonDocument.Parse(daysJson);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
                return (0, 0);
            var days = 0;
            var stops = 0;
            foreach (var day in document.RootElement.EnumerateArray())
            {
                days++;
                if (day.TryGetProperty("stops", out var stopArray)
                    && stopArray.ValueKind == JsonValueKind.Array)
                    stops += stopArray.GetArrayLength();
            }
            return (days, stops);
        }
        catch (JsonException)
        {
            return (0, 0);
        }
    }
}
