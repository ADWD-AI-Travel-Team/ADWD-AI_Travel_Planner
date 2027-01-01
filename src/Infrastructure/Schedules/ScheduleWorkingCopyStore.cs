using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AITravelPlanner.Application.Groups;
using AITravelPlanner.Application.Schedules;
using Domain.Entities;
using Infrastructure.Persistence;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AITravelPlanner.Infrastructure.Schedules;

/// <summary>
/// F8 shared working copy: current group members replace the full working
/// revision at an expected revision. One monotonic revision chain, durable
/// per-member receipts, durable attempt limiting and atomic commit.
/// </summary>
public sealed class ScheduleWorkingCopyStore(AppDbContext dbContext, TimeProvider timeProvider) : IScheduleWorkingCopyStore
{
    private const int MaxAttemptsPerMinute = 60;
    private static readonly JsonSerializerOptions DaysJsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly JsonSerializerOptions FingerprintOptions =
        new(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = false,
            AllowDuplicateProperties = false
        };

    public async Task<GroupOperationResult<WorkingCopyRead>> ReadAsync(
        Guid accountId,
        Guid sessionId,
        Guid scheduleId,
        CancellationToken cancellationToken)
    {
        var auth = await ResolveAuthorizedAsync(accountId, sessionId, scheduleId, cancellationToken);
        if (auth.Error is not null)
            return auth.Error;

        var (schedule, plan) = (auth.Schedule!, auth.Plan!);
        var revision = await dbContext.ScheduleRevisions.AsNoTracking()
            .SingleAsync(
                item => item.ScheduleId == scheduleId && item.Revision == schedule.CurrentRevision,
                cancellationToken);
        if (!await GroupMembershipLock.AcquireAsync(dbContext, plan.GroupId, cancellationToken)
            || !await IsCurrentMemberAsync(plan.GroupId, accountId, cancellationToken))
            return GroupOperationResult<WorkingCopyRead>.Failure(
                403, "group-membership-required", "You are not a member of this group.");

        return GroupOperationResult<WorkingCopyRead>.Success(new WorkingCopyRead(
            schedule.ScheduleId,
            plan.CreationMode,
            plan.GroupId,
            schedule.CurrentRevision,
            schedule.SavedRevision,
            plan.OwnerAccountId == accountId,
            schedule.SavedRevision != schedule.CurrentRevision,
            DeserializeDays(revision.Days),
            DeserializeStrings(revision.RemovedPinnedPlaceIds),
            revision.PinRemovalAcknowledged,
            schedule.UpdatedAt));
    }

    public async Task<WorkingCopyWriteOutcome> UpdateAsync(
        Guid accountId,
        Guid sessionId,
        Guid scheduleId,
        Guid mutationId,
        WorkingCopyUpdateRequest request,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await UpdateOnceAsync(
                    accountId, sessionId, scheduleId, mutationId, request, cancellationToken);
            }
            catch (Exception exception) when (
                attempt < 2 && PostgresTransactionErrors.IsRetryableTransactionConflict(exception))
            {
                dbContext.ChangeTracker.Clear();
            }
        }
    }

    private async Task<WorkingCopyWriteOutcome> UpdateOnceAsync(
        Guid accountId,
        Guid sessionId,
        Guid scheduleId,
        Guid mutationId,
        WorkingCopyUpdateRequest request,
        CancellationToken cancellationToken)
    {
        dbContext.ChangeTracker.Clear();
        var auth = await ResolveAuthorizedAsync(accountId, sessionId, scheduleId, cancellationToken);
        if (auth.Error is not null)
            return new WorkingCopyWriteOutcome(ToWriteError(auth.Error));

        var (_, plan) = (auth.Schedule!, auth.Plan!);
        if (Validate(request, plan) is { } invalid)
            return new WorkingCopyWriteOutcome(invalid);

        var fingerprint = Fingerprint(request);
        var existing = await dbContext.ScheduleMutations.AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.ScheduleId == scheduleId
                    && item.ActorAccountId == accountId
                    && item.MutationId == mutationId,
                cancellationToken);
        if (existing is not null)
        {
            if (!string.Equals(existing.RequestFingerprint, fingerprint, StringComparison.Ordinal))
                return new WorkingCopyWriteOutcome(GroupOperationResult<WorkingCopyUpdateResult>.Failure(
                    409, "idempotency-key-reused",
                    "The idempotency key was used for another request."));
            return await ReplayAsync(scheduleId, existing.ResultRevision, cancellationToken);
        }

        if (await CheckAndIncrementAttemptAsync(scheduleId, accountId, cancellationToken) is { } limited)
            return new WorkingCopyWriteOutcome(limited);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted, cancellationToken);
        try
        {
            var session = await dbContext.Sessions
                .FromSqlInterpolated($"SELECT * FROM sessions WHERE id = {sessionId} FOR SHARE")
                .AsNoTracking().SingleOrDefaultAsync(cancellationToken);
            if (session is null || session.AccountId != accountId
                || session.RevokedAt is not null || session.ExpiresAt <= DateTimeOffset.UtcNow)
                return new WorkingCopyWriteOutcome(GroupOperationResult<WorkingCopyUpdateResult>.Failure(
                    401, "unauthenticated", "A valid enabled session is required."));

            var locked = await dbContext.Schedules
                .FromSqlInterpolated($"SELECT * FROM schedules WHERE schedule_id = {scheduleId} FOR UPDATE")
                .ToArrayAsync(cancellationToken);
            var schedule = locked.SingleOrDefault();
            if (schedule is null || schedule.SavedRevision is null)
                return new WorkingCopyWriteOutcome(GroupOperationResult<WorkingCopyUpdateResult>.Failure(
                    404, "schedule-not-found", "The schedule is unavailable."));

            var currentPlan = await dbContext.PlanningSessions.AsNoTracking()
                .Include(item => item.Members)
                .SingleAsync(item => item.PlanningSessionId == schedule.PlanningSessionId, cancellationToken);
            if (!await GroupMembershipLock.AcquireAsync(dbContext, currentPlan.GroupId, cancellationToken)
                || !await IsCurrentMemberAsync(currentPlan.GroupId, accountId, cancellationToken))
                return new WorkingCopyWriteOutcome(GroupOperationResult<WorkingCopyUpdateResult>.Failure(
                    403, "group-membership-required", "You are not a member of this group."));

            var concurrentReceipt = await dbContext.ScheduleMutations.AsNoTracking()
                .SingleOrDefaultAsync(
                    item => item.ScheduleId == scheduleId
                        && item.ActorAccountId == accountId
                        && item.MutationId == mutationId,
                    cancellationToken);
            if (concurrentReceipt is not null)
            {
                if (!string.Equals(concurrentReceipt.RequestFingerprint, fingerprint, StringComparison.Ordinal))
                    return new WorkingCopyWriteOutcome(GroupOperationResult<WorkingCopyUpdateResult>.Failure(
                        409, "idempotency-key-reused",
                        "The idempotency key was used for another request."));
                var replay = await ReadResultAsync(schedule, concurrentReceipt.ResultRevision, cancellationToken);
                return new WorkingCopyWriteOutcome(
                    GroupOperationResult<WorkingCopyUpdateResult>.Success(replay with { RetryReplay = true }));
            }

            if (schedule.CurrentRevision != request.ExpectedRevision)
            {
                var snapshot = await ReadConflictAsync(schedule, accountId, cancellationToken);
                return new WorkingCopyWriteOutcome(
                    GroupOperationResult<WorkingCopyUpdateResult>.Failure(
                        409, "working-copy-conflict",
                        "The working copy changed. Review the latest version before reapplying your edits.",
                        schedule.CurrentRevision),
                    snapshot);
            }

            var previous = await dbContext.ScheduleRevisions.AsNoTracking()
                .SingleAsync(
                    item => item.ScheduleId == scheduleId && item.Revision == request.ExpectedRevision,
                    cancellationToken);
            var previousRemovals = DeserializeStrings(previous.RemovedPinnedPlaceIds).ToHashSet(StringComparer.Ordinal);
            var newRemovals = request.RemovedPinnedPlaceIds
                .Where(placeId => !previousRemovals.Contains(placeId))
                .ToArray();
            var isOwner = currentPlan.OwnerAccountId == accountId;
            if (newRemovals.Length > 0
                && (!isOwner || !request.PinRemovalAcknowledged))
                return new WorkingCopyWriteOutcome(GroupOperationResult<WorkingCopyUpdateResult>.Failure(
                    403, "pin-removal-not-acknowledged",
                    "Removing an original pin requires owner acknowledgment."));

            var now = DateTimeOffset.UtcNow;
            var daysJson = JsonSerializer.Serialize(request.Days, DaysJsonOptions);
            var removedJson = JsonSerializer.Serialize(request.RemovedPinnedPlaceIds, DaysJsonOptions);
            var next = request.ExpectedRevision + 1;
            dbContext.ScheduleRevisions.Add(new ScheduleRevision
            {
                ScheduleId = scheduleId,
                Revision = next,
                Days = daysJson,
                RemovedPinnedPlaceIds = removedJson,
                ContentHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(daysJson))),
                EditedByAccountId = accountId,
                PinRemovalAcknowledged = request.PinRemovalAcknowledged || previous.PinRemovalAcknowledged
            });
            dbContext.ScheduleMutations.Add(new ScheduleMutation
            {
                ScheduleId = scheduleId,
                ActorAccountId = accountId,
                MutationId = mutationId,
                ExpectedRevision = request.ExpectedRevision,
                RequestFingerprint = fingerprint,
                ResultRevision = next
            });
            schedule.CurrentRevision = next;
            schedule.UpdatedAt = now;
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new WorkingCopyWriteOutcome(GroupOperationResult<WorkingCopyUpdateResult>.Success(
                new WorkingCopyUpdateResult(
                    scheduleId, next, schedule.SavedRevision,
                    schedule.SavedRevision != next,
                    request.Days, request.RemovedPinnedPlaceIds,
                    request.PinRemovalAcknowledged || previous.PinRemovalAcknowledged,
                    false)));
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(cancellationToken);
            dbContext.ChangeTracker.Clear();
            return new WorkingCopyWriteOutcome(GroupOperationResult<WorkingCopyUpdateResult>.Failure(
                503, "persistence-unavailable",
                "The working copy could not be saved. No changes were applied."));
        }
    }

    private async Task<WorkingCopyWriteOutcome> ReplayAsync(
        Guid scheduleId, long resultRevision, CancellationToken cancellationToken)
    {
        var schedule = await dbContext.Schedules.AsNoTracking()
            .SingleAsync(item => item.ScheduleId == scheduleId, cancellationToken);
        var result = await ReadResultAsync(schedule, resultRevision, cancellationToken);
        return new WorkingCopyWriteOutcome(
            GroupOperationResult<WorkingCopyUpdateResult>.Success(result with { RetryReplay = true }));
    }

    private async Task<WorkingCopyUpdateResult> ReadResultAsync(
        Schedule schedule, long revision, CancellationToken cancellationToken)
    {
        var stored = await dbContext.ScheduleRevisions.AsNoTracking()
            .SingleAsync(
                item => item.ScheduleId == schedule.ScheduleId && item.Revision == revision,
                cancellationToken);
        return new WorkingCopyUpdateResult(
            schedule.ScheduleId,
            revision,
            schedule.SavedRevision,
            schedule.SavedRevision != schedule.CurrentRevision,
            DeserializeDays(stored.Days),
            DeserializeStrings(stored.RemovedPinnedPlaceIds),
            stored.PinRemovalAcknowledged,
            false);
    }

    private async Task<WorkingCopyConflict?> ReadConflictAsync(
        Schedule schedule, Guid accountId, CancellationToken cancellationToken)
    {
        var plan = await dbContext.PlanningSessions.AsNoTracking()
            .Where(item => item.PlanningSessionId == schedule.PlanningSessionId)
            .Select(item => new { item.GroupId })
            .SingleAsync(cancellationToken);
        if (!await GroupMembershipLock.AcquireAsync(dbContext, plan.GroupId, cancellationToken)
            || !await IsCurrentMemberAsync(plan.GroupId, accountId, cancellationToken))
            return null;

        var latest = await dbContext.ScheduleRevisions.AsNoTracking()
            .SingleAsync(
                item => item.ScheduleId == schedule.ScheduleId
                    && item.Revision == schedule.CurrentRevision,
                cancellationToken);
        return new WorkingCopyConflict(
            schedule.CurrentRevision,
            schedule.SavedRevision,
            DeserializeDays(latest.Days),
            DeserializeStrings(latest.RemovedPinnedPlaceIds),
            latest.PinRemovalAcknowledged,
            schedule.UpdatedAt);
    }

    private async Task<GroupOperationResult<WorkingCopyUpdateResult>?> CheckAndIncrementAttemptAsync(
        Guid scheduleId, Guid accountId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var window = new DateTimeOffset(
            now.UtcDateTime.Ticks - now.UtcDateTime.Ticks % TimeSpan.TicksPerMinute,
            TimeSpan.Zero);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted, cancellationToken);
        var attempts = await dbContext.ScheduleUpdateAttempts
            .FromSqlInterpolated(
                $"SELECT * FROM schedule_update_attempts WHERE schedule_id = {scheduleId} AND actor_account_id = {accountId} AND window_start = {window} FOR UPDATE")
            .ToArrayAsync(cancellationToken);
        var row = attempts.SingleOrDefault();
        if (row is not null && row.AttemptCount >= MaxAttemptsPerMinute)
        {
            await transaction.RollbackAsync(cancellationToken);
            return GroupOperationResult<WorkingCopyUpdateResult>.Failure(
                429, "update-rate-limit-exceeded",
                "Too many working-copy updates. Try again in the next minute.");
        }

        if (row is null)
            dbContext.ScheduleUpdateAttempts.Add(new ScheduleUpdateAttempt
            {
                ScheduleId = scheduleId,
                ActorAccountId = accountId,
                WindowStart = window,
                AttemptCount = 1
            });
        else
            row.AttemptCount++;

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
        return null;
    }

    private static GroupOperationResult<WorkingCopyUpdateResult> ToWriteError(
        GroupOperationResult<WorkingCopyRead> error)
        => GroupOperationResult<WorkingCopyUpdateResult>.Failure(
            error.StatusCode,
            error.Code ?? "internal-error",
            error.Detail ?? "The request failed.",
            error.CurrentRevision,
            error.Errors);

    private async Task<(Schedule? Schedule, PlanningSession? Plan,
        GroupOperationResult<WorkingCopyRead>? Error)> ResolveAuthorizedAsync(
        Guid accountId,
        Guid sessionId,
        Guid scheduleId,
        CancellationToken cancellationToken)
    {
        var session = await dbContext.Sessions.AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.Id == sessionId && item.AccountId == accountId
                    && item.RevokedAt == null && item.ExpiresAt > DateTimeOffset.UtcNow,
                cancellationToken);
        if (session is null)
            return (null, null, GroupOperationResult<WorkingCopyRead>.Failure(
                401, "unauthenticated", "A valid enabled session is required."));
        var status = await dbContext.Users.AsNoTracking()
            .Where(item => item.Id == accountId).Select(item => item.Status)
            .SingleOrDefaultAsync(cancellationToken);
        if (status != "active")
            return (null, null, GroupOperationResult<WorkingCopyRead>.Failure(
                401, "unauthenticated", "A valid enabled session is required."));

        var schedule = await dbContext.Schedules.AsNoTracking()
            .SingleOrDefaultAsync(item => item.ScheduleId == scheduleId, cancellationToken);
        if (schedule is null || schedule.SavedRevision is null)
            return (null, null, GroupOperationResult<WorkingCopyRead>.Failure(
                404, "schedule-not-found", "The schedule is unavailable."));

        var plan = await dbContext.PlanningSessions.AsNoTracking()
            .Include(item => item.Members)
            .SingleAsync(item => item.PlanningSessionId == schedule.PlanningSessionId, cancellationToken);
        if (!await GroupMembershipLock.AcquireAsync(dbContext, plan.GroupId, cancellationToken)
            || !await IsCurrentMemberAsync(plan.GroupId, accountId, cancellationToken))
            return (null, null, GroupOperationResult<WorkingCopyRead>.Failure(
                403, "group-membership-required", "You are not a member of this group."));

        return (schedule, plan, null);
    }

    private async Task<bool> IsCurrentMemberAsync(
        Guid groupId, Guid accountId, CancellationToken cancellationToken)
        => await dbContext.GroupMemberships.AsNoTracking()
            .AnyAsync(item => item.GroupId == groupId && item.AccountId == accountId, cancellationToken);

    private static string Fingerprint(WorkingCopyUpdateRequest request)
        => Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            scope = "working-copy",
            expectedRevision = request.ExpectedRevision,
            request.Days,
            request.RemovedPinnedPlaceIds,
            request.PinRemovalAcknowledged
        }, FingerprintOptions)));

    private static GroupOperationResult<WorkingCopyUpdateResult>? Validate(
        WorkingCopyUpdateRequest request, PlanningSession plan)
    {
        var errors = new List<GroupValidationError>();
        if (request.ExpectedRevision < 1)
            errors.Add(new GroupValidationError("/expectedRevision", "Must be at least 1."));
        if (request.Days is null || !ScheduleSizeLimits.AllowsDayCount(request.Days.Count))
            errors.Add(new GroupValidationError("/days", "Provide between 1 and 7 days."));
        else
        {
            var boundDates = plan.Dates.EnumerateArray()
                .Select(item => item.GetString())
                .Where(item => item is not null)
                .ToHashSet(StringComparer.Ordinal);
            foreach (var (day, dayIndex) in request.Days.Select((value, index) => (value, index)))
            {
                if (!boundDates.Contains(day.Date))
                    errors.Add(new GroupValidationError($"/days/{dayIndex}/date", "Date is outside the trip."));
                if (day.Stops is null || !ScheduleSizeLimits.AllowsStopCount(day.Stops.Count))
                {
                    errors.Add(new GroupValidationError($"/days/{dayIndex}/stops", "Each day needs 1 to 12 stops."));
                    continue;
                }

                for (var stopIndex = 0; stopIndex < day.Stops.Count; stopIndex++)
                {
                    var stop = day.Stops[stopIndex];
                    if (!TimeOnly.TryParseExact(stop.StartTime, "HH:mm", out var start)
                        || !TimeOnly.TryParseExact(stop.EndTime, "HH:mm", out var end)
                        || start >= end)
                        errors.Add(new GroupValidationError(
                            $"/days/{dayIndex}/stops/{stopIndex}", "Stop times must be valid HH:mm with start before end."));
                    if (stop.Items is null || stop.Items.Count == 0)
                        errors.Add(new GroupValidationError(
                            $"/days/{dayIndex}/stops/{stopIndex}/items", "Every stop needs at least one item."));
                    else if (stop.Items.Any(item =>
                        item.Quantity is < 1 or > 99
                        || !plan.Members.Any(member =>
                            string.Equals(member.TravelerAlias, item.TravelerAlias, StringComparison.Ordinal))))
                        errors.Add(new GroupValidationError(
                            $"/days/{dayIndex}/stops/{stopIndex}/items",
                            "Each item needs a quantity from 1 to 99 and a known traveler alias."));
                }
            }
        }

        if (request.RemovedPinnedPlaceIds is null)
            errors.Add(new GroupValidationError("/removedPinnedPlaceIds", "Array is required."));
        if (errors.Count == 0)
            return null;
        var tooLarge = errors.Any(error =>
            error.Pointer.EndsWith("/stops", StringComparison.Ordinal)
            || error.Detail.Contains("quantity", StringComparison.OrdinalIgnoreCase)
            || error.Detail.Contains("alias", StringComparison.OrdinalIgnoreCase));
        return GroupOperationResult<WorkingCopyUpdateResult>.Failure(
            tooLarge ? 422 : 400,
            tooLarge ? "schedule-too-large" : "invalid-working-copy-request",
            tooLarge
                ? "The working copy exceeds the structural limits."
                : "The working copy request is invalid.",
            errors: errors);
    }

    private static IReadOnlyList<SaveDay> DeserializeDays(string json)
        => JsonSerializer.Deserialize<IReadOnlyList<SaveDay>>(json, DaysJsonOptions) ?? [];

    private static IReadOnlyList<string> DeserializeStrings(string json)
        => JsonSerializer.Deserialize<IReadOnlyList<string>>(json, DaysJsonOptions) ?? [];
}
