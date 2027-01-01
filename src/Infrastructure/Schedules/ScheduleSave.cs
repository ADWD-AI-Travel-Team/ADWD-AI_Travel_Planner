using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AITravelPlanner.Application.Mcp;
using AITravelPlanner.Application.Places;
using AITravelPlanner.Application.Schedules;
using AITravelPlanner.Domain.Places;
using AITravelPlanner.Infrastructure.Graph1;
using AITravelPlanner.Infrastructure.Places;
using AITravelPlanner.Infrastructure.Observability;
using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AITravelPlanner.Infrastructure.Schedules;

/// <summary>
/// F6 Save: revalidates the exact persisted revision against V1-V5 and makes it
/// group-visible only after an atomic commit. Exact retries return the stored result.
/// </summary>
public sealed class ScheduleSave(
    AppDbContext dbContext,
    IPlaceCatalog placeCatalog,
    TravelMatrixReader matrixReader,
    IOptions<McpToolOptions> options,
    IWebHostEnvironment environment) : IScheduleSave
{
    private static readonly JsonSerializerOptions RequestJsonOptions =
        new(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = false,
            UnmappedMemberHandling =
                System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
        };
    public async Task<SaveOutcome> SaveAsync(
        Guid accountId,
        Guid sessionId,
        Guid scheduleId,
        Guid mutationId,
        SaveRequest request,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await SaveOnceAsync(
                    accountId, sessionId, scheduleId, mutationId, request, cancellationToken);
            }
            catch (Exception exception) when (
                attempt < 2 && Graph1DatabaseErrors.IsRetryableTransactionConflict(exception))
            {
                dbContext.ChangeTracker.Clear();
            }
        }
    }

    private async Task<SaveOutcome> SaveOnceAsync(
        Guid accountId,
        Guid sessionId,
        Guid scheduleId,
        Guid mutationId,
        SaveRequest request,
        CancellationToken cancellationToken)
    {
        dbContext.ChangeTracker.Clear();
        IReadOnlyList<PlaceCatalogRecord> catalog;
        try
        {
            catalog = (await placeCatalog.ReadAsync(cancellationToken))
                .Where(place => place.PublicationState == "published"
                    && !place.IsDeleted && !place.PlanningRestricted)
                .ToArray();
        }
        catch (PlaceCatalogUnavailableException)
        {
            return SaveOutcome.Failure(503, "validation-data-unavailable", "The place catalog is unavailable.");
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted, cancellationToken);
        var session = await dbContext.Sessions
            .FromSqlInterpolated($"SELECT * FROM sessions WHERE id = {sessionId} FOR SHARE")
            .AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (session is null || session.AccountId != accountId
            || session.RevokedAt is not null || session.ExpiresAt <= DateTimeOffset.UtcNow)
            return SaveOutcome.Failure(401, "unauthenticated", "A valid enabled session is required.");
        var userStatus = await dbContext.Users.AsNoTracking()
            .Where(item => item.Id == accountId).Select(item => item.Status)
            .SingleOrDefaultAsync(cancellationToken);
        if (userStatus != "active")
            return SaveOutcome.Failure(401, "unauthenticated", "A valid enabled session is required.");

        var schedules = await dbContext.Schedules
            .FromSqlInterpolated($"SELECT * FROM schedules WHERE schedule_id = {scheduleId} FOR UPDATE")
            .ToArrayAsync(cancellationToken);
        var schedule = schedules.SingleOrDefault();
        if (schedule is null || schedule.ArchivedAt is not null)
            return SaveOutcome.Failure(404, "schedule-not-found", "The schedule is unavailable.");

        var planning = await dbContext.PlanningSessions.AsTracking()
            .Include(item => item.Members)
            .SingleAsync(item => item.PlanningSessionId == schedule.PlanningSessionId, cancellationToken);
        if (planning.OwnerAccountId != accountId)
            return SaveOutcome.Failure(403, "not-schedule-owner", "You cannot save another member's schedule.");
        if (!await Graph1GroupLock.AcquireAsync(dbContext, planning.GroupId, cancellationToken))
            return SaveOutcome.Failure(403, "group-membership-required", "You are not a member of this group.");
        var currentMembers = await dbContext.GroupMemberships.AsNoTracking()
            .Where(item => item.GroupId == planning.GroupId)
            .Select(item => item.AccountId).ToArrayAsync(cancellationToken);
        if (!currentMembers.Contains(accountId))
            return SaveOutcome.Failure(403, "group-membership-required", "You are not a member of this group.");
        if (!currentMembers.ToHashSet().SetEquals(planning.Members.Select(item => item.AccountId)))
            return SaveOutcome.Failure(409, "planning-context-changed", "The planning group membership changed.");

        var fingerprint = Fingerprint(request);
        var mutations = await dbContext.ScheduleMutations.AsNoTracking()
            .Where(item => item.ScheduleId == scheduleId && item.ActorAccountId == accountId
                && item.MutationId == mutationId)
            .ToArrayAsync(cancellationToken);
        if (mutations.SingleOrDefault() is { } stored)
        {
            if (!string.Equals(stored.RequestFingerprint, fingerprint, StringComparison.Ordinal))
                return SaveOutcome.Failure(
                    409, "idempotency-key-reused", "The idempotency key was used for another request.");
            var storedResult = await ReadStoredResultAsync(schedule, stored.ResultRevision, cancellationToken);
            return SaveOutcome.Success(storedResult, 200);
        }

        if (schedule.CurrentRevision != request.Revision)
            return SaveOutcome.Failure(
                409, "revision-conflict", "The schedule changed. Reload it before saving.",
                currentRevision: schedule.CurrentRevision);
        if (schedule.SavedRevision == request.Revision)
            return SaveOutcome.Failure(409, "already-saved", "This revision is already saved.");

        if (request.Days.Count is < 1 or > 7
            || request.Days.Any(day => day.Stops.Count is < 1 or > 12))
            return SaveOutcome.Failure(422, "schedule-too-large", "The schedule exceeds the structural limits.");

        var persisted = await dbContext.ScheduleRevisions.AsNoTracking()
            .SingleOrDefaultAsync(item => item.ScheduleId == scheduleId && item.Revision == request.Revision,
                cancellationToken);
        if (persisted is null)
            return SaveOutcome.Failure(
                409, "revision-conflict", "The schedule changed. Reload it before saving.",
                currentRevision: schedule.CurrentRevision);
        var persistedDays = JsonSerializer.Deserialize<IReadOnlyList<SaveDay>>(
            persisted.Days, RequestJsonOptions) ?? [];
        if (!persistedDays.SequenceEqual(request.Days, DaysJsonComparer.Instance))
            return SaveOutcome.Failure(
                409,
                "draft-changed",
                "The submitted schedule is not the persisted revision. Save your edits to the draft first.",
                currentRevision: schedule.CurrentRevision);
        var previouslyRemovedPins = JsonSerializer.Deserialize<IReadOnlyList<string>>(
            persisted.RemovedPinnedPlaceIds, RequestJsonOptions) ?? [];
        if (!persisted.PinRemovalAcknowledged
            && request.RemovedPinnedPlaceIds.Any(
                placeId => !previouslyRemovedPins.Contains(placeId, StringComparer.Ordinal)))
            return SaveOutcome.Failure(
                422, "invalid-schedule",
                "An original pin removal is missing owner acknowledgment.");

        if (planning.TotalBudgetVnd is not { } groupTotal)
            return SaveOutcome.Failure(422, "invalid-schedule", "A required budget is not configured.");
        var caps = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var member in planning.Members)
        {
            if (member.CapVnd is not { } cap)
                return SaveOutcome.Failure(422, "invalid-schedule", "A required budget is not configured.");
            caps.Add(member.TravelerAlias, cap);
        }

        TravelMatrix matrix;
        try
        {
            matrix = await matrixReader.ReadAsync(cancellationToken);
        }
        catch (TravelMatrixUnavailableException)
        {
            await transaction.RollbackAsync(cancellationToken);
            return SaveOutcome.Failure(503, "validation-data-unavailable", "The travel matrix is unavailable.");
        }

        var weather = await ReadWeatherAsync(cancellationToken);
        if (weather is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return SaveOutcome.Failure(503, "validation-data-unavailable", "The weather source is unavailable.");
        }

        var context = new ValidationContext(
            catalog.ToDictionary(place => place.SourcePlaceId, StringComparer.Ordinal),
            catalog.SelectMany(place => place.MenuItems.Select(item => (Place: place, Item: item)))
                .ToDictionary(entry => entry.Item.SourceItemId, StringComparer.Ordinal),
            matrix.PlaceIndexes,
            matrix.Minutes,
            weather,
            caps,
            groupTotal);
        var runId = await dbContext.AgentRuns.AsNoTracking()
            .Where(item => item.PlanningSessionId == planning.PlanningSessionId)
            .Select(item => (Guid?)item.RunId).SingleOrDefaultAsync(cancellationToken);
        IReadOnlyList<SaveViolation> violations;
        IReadOnlyDictionary<string, long> totals;
        using (var validation = PlanningTelemetry.Start(
                   "backend.final_validator", runId, planning.PlanningSessionId))
        {
            validation.Set("schedule.revision", request.Revision);
            validation.Set("validation.phase", "F6");
            violations = ScheduleValidator.Validate(context, request, out totals);
            validation.Set("validation.violation_count", violations.Count);
            foreach (var rule in new[] { "V1", "V2", "V3", "V4", "V5" })
                validation.Set($"validation.{rule}.count", violations.Count(item => item.Rule == rule));
            PlanningTelemetry.RecordValidation("F6", violations.Count == 0, violations.Select(item => item.Rule));
            validation.Complete(violations.Count == 0 ? "passed" : "blocked");
        }
        if (violations.Count > 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            return SaveOutcome.Failure(
                422, "invalid-schedule", "Fix the listed schedule issues before saving.", violations);
        }

        var now = DateTimeOffset.UtcNow;
        var revision = await dbContext.ScheduleRevisions
            .SingleAsync(item => item.ScheduleId == scheduleId && item.Revision == request.Revision,
                cancellationToken);
        var members = totals.Select(item => new SaveMemberCost(item.Key, item.Value)).ToArray();
        var evidence = JsonSerializer.SerializeToElement(new
        {
            groupTotalVnd = totals.Values.Sum(),
            members,
            caps,
            planningSessionTotalVnd = groupTotal,
            contentHash = revision.ContentHash,
            savedAt = now
        });
        revision.SavedAt = now;
        revision.SavedEvidence = evidence.GetRawText();
        schedule.SavedRevision = request.Revision;
        schedule.UpdatedAt = now;
        dbContext.ScheduleMutations.Add(new ScheduleMutation
        {
            ScheduleId = scheduleId,
            ActorAccountId = accountId,
            MutationId = mutationId,
            ExpectedRevision = request.Revision,
            RequestFingerprint = fingerprint,
            ResultRevision = request.Revision
        });
        var isFirstSave = planning.FirstSavedAt is null;
        if (isFirstSave)
            planning.FirstSavedAt = now;
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return SaveOutcome.Success(
            new SaveResult(scheduleId, request.Revision, request.Revision,
                totals.Values.Sum(), members, now),
            isFirstSave ? 201 : 200);
    }

    private async Task<SaveResult> ReadStoredResultAsync(
        Schedule schedule, long revision, CancellationToken cancellationToken)
    {
        var stored = await dbContext.ScheduleRevisions.AsNoTracking()
            .SingleAsync(item => item.ScheduleId == schedule.ScheduleId && item.Revision == revision,
                cancellationToken);
        var evidence = stored.SavedEvidence is null
            ? (JsonElement?)null
            : JsonDocument.Parse(stored.SavedEvidence).RootElement;
        var groupTotal = evidence is { } root && root.TryGetProperty("GroupTotalVnd", out var total)
            ? total.GetInt64()
            : 0;
        var members = evidence is { } value && value.TryGetProperty("Members", out var list)
            ? list.EnumerateArray()
                .Select(item => new SaveMemberCost(
                    item.GetProperty("TravelerAlias").GetString() ?? string.Empty,
                    item.GetProperty("TotalVnd").GetInt64()))
                .ToArray()
            : [];
        return new SaveResult(
            schedule.ScheduleId,
            revision,
            schedule.SavedRevision ?? revision,
            groupTotal,
            members,
            stored.SavedAt ?? DateTimeOffset.UtcNow);
    }

    private async Task<IReadOnlyDictionary<string, IReadOnlyList<int>>?> ReadWeatherAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = File.OpenRead(
                ResolveDataPath(options.Value.WeatherDataPath, "weather_forecast.json"));
            var root = await JsonSerializer.DeserializeAsync<JsonElement>(
                stream, cancellationToken: cancellationToken);
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("days", out var daysElement)
                || daysElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var days = new Dictionary<string, IReadOnlyList<int>>(StringComparer.Ordinal);
            foreach (var dayProperty in daysElement.EnumerateObject())
            {
                if (dayProperty.Value.ValueKind != JsonValueKind.Object
                    || !dayProperty.Value.TryGetProperty("rain", out var rainElement)
                    || rainElement.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                days[dayProperty.Name] = rainElement.EnumerateArray()
                    .Select(value => value.ValueKind == JsonValueKind.Number
                        && value.TryGetInt32(out var probability) ? probability : -1)
                    .ToArray();
            }

            return days;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private string ResolveDataPath(string? configuredPath, string defaultFileName)
    {
        var root = environment.ContentRootPath;
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            return Path.GetFullPath(Path.IsPathRooted(configuredPath)
                ? configuredPath
                : Path.Combine(root, configuredPath));
        }

        var publishedPath = Path.Combine(root, "atp-data-export", defaultFileName);
        return File.Exists(publishedPath)
            ? publishedPath
            : Path.GetFullPath(Path.Combine(root, "..", "..", "atp-data-export", defaultFileName));
    }

    private static string Fingerprint(SaveRequest request)
    {
        var canonical = JsonSerializer.Serialize(request);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    /// <summary>
    /// Compares a persisted revision with a submitted one by value. The records are
    /// positional, but their list members compare by reference, so a plain
    /// <c>SequenceEqual</c> would report every valid submission as changed.
    /// </summary>
    private sealed class DaysJsonComparer : IEqualityComparer<SaveDay>
    {
        public static readonly DaysJsonComparer Instance = new();

        public bool Equals(SaveDay? left, SaveDay? right)
            => left is not null && right is not null
                && string.Equals(left.Date, right.Date, StringComparison.Ordinal)
                && left.Stops.SequenceEqual(right.Stops, StopComparer.Instance);

        public int GetHashCode(SaveDay day)
            => HashCode.Combine(day.Date, day.Stops.Count);
    }

    private sealed class StopComparer : IEqualityComparer<SaveStop>
    {
        public static readonly StopComparer Instance = new();

        public bool Equals(SaveStop? left, SaveStop? right)
            => left is not null && right is not null
                && string.Equals(left.PlaceId, right.PlaceId, StringComparison.Ordinal)
                && string.Equals(left.StartTime, right.StartTime, StringComparison.Ordinal)
                && string.Equals(left.EndTime, right.EndTime, StringComparison.Ordinal)
                && left.Items.SequenceEqual(right.Items);

        public int GetHashCode(SaveStop stop)
            => HashCode.Combine(stop.PlaceId, stop.StartTime, stop.EndTime, stop.Items.Count);
    }
}
