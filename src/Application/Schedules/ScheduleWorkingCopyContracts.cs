using AITravelPlanner.Application.Groups;

namespace AITravelPlanner.Application.Schedules;

public sealed record WorkingCopyRead(
    Guid ScheduleId,
    string CreationMode,
    Guid GroupId,
    long CurrentRevision,
    long? SavedRevision,
    bool IsOwner,
    bool HasUnsavedChanges,
    IReadOnlyList<SaveDay> Days,
    IReadOnlyList<string> RemovedPinnedPlaceIds,
    bool PinRemovalAcknowledged,
    DateTimeOffset UpdatedAt);

public sealed record WorkingCopyUpdateRequest(
    long ExpectedRevision,
    IReadOnlyList<SaveDay> Days,
    IReadOnlyList<string> RemovedPinnedPlaceIds,
    bool PinRemovalAcknowledged);

public sealed record WorkingCopyUpdateResult(
    Guid ScheduleId,
    long Revision,
    long? SavedRevision,
    bool HasUnsavedChanges,
    IReadOnlyList<SaveDay> Days,
    IReadOnlyList<string> RemovedPinnedPlaceIds,
    bool PinRemovalAcknowledged,
    bool RetryReplay);

public sealed record WorkingCopyConflict(
    long CurrentRevision,
    long? SavedRevision,
    IReadOnlyList<SaveDay> Days,
    IReadOnlyList<string> RemovedPinnedPlaceIds,
    bool PinRemovalAcknowledged,
    DateTimeOffset UpdatedAt);

public sealed record WorkingCopyWriteOutcome(
    GroupOperationResult<WorkingCopyUpdateResult> Result,
    WorkingCopyConflict? Conflict = null);

public interface IScheduleWorkingCopyStore
{
    Task<GroupOperationResult<WorkingCopyRead>> ReadAsync(
        Guid accountId,
        Guid sessionId,
        Guid scheduleId,
        CancellationToken cancellationToken);

    Task<WorkingCopyWriteOutcome> UpdateAsync(
        Guid accountId,
        Guid sessionId,
        Guid scheduleId,
        Guid mutationId,
        WorkingCopyUpdateRequest request,
        CancellationToken cancellationToken);
}
