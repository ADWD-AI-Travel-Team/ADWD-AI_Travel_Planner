using AITravelPlanner.Application.Schedules;

namespace Application.Abstractions.Storage;

/// <summary>Reads and edits the owner's private schedule draft before Save.</summary>
public interface IScheduleDraftStore
{
    Task<ScheduleDraftRead?> ReadAsync(
        Guid accountId, Guid sessionId, Guid scheduleId, CancellationToken cancellationToken);

    Task<ScheduleContextRead?> ReadContextAsync(
        Guid accountId, Guid sessionId, Guid scheduleId, CancellationToken cancellationToken);

    Task<PlannerListRead?> ListAsync(
        Guid accountId, Guid sessionId, CancellationToken cancellationToken);

    Task<ScheduleDraftWrite> CreateAsync(
        Guid accountId,
        Guid sessionId,
        Guid runId,
        IReadOnlyList<SaveDay> days,
        CancellationToken cancellationToken);

    Task<ScheduleDraftWrite> CreateManualAsync(
        Guid accountId,
        Guid sessionId,
        ManualDraftCreateRequest request,
        CancellationToken cancellationToken);

    Task<ScheduleDraftWrite> UpdateAsync(
        Guid accountId,
        Guid sessionId,
        Guid scheduleId,
        long expectedRevision,
        IReadOnlyList<SaveDay> days,
        CancellationToken cancellationToken);
}

public sealed record ScheduleDraftRead(
    Guid ScheduleId,
    long Revision,
    long? SavedRevision,
    string Days,
    string RemovedPinnedPlaceIds);

public sealed record ScheduleDraftWrite(
    ScheduleDraftRead? Draft,
    int StatusCode,
    string? Code,
    string? Detail,
    long? CurrentRevision)
{
    public bool IsSuccess => Code is null;
}
