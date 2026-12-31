namespace Application.Abstractions.Storage;

/// <summary>Group-level saved plan listing, pinning and owner-only private draft archival.</summary>
public interface IGroupPlanStore
{
    Task<GroupPlanListOutcome?> ListSavedPlansAsync(
        Guid accountId,
        Guid groupId,
        CancellationToken cancellationToken);

    Task<GroupPlanPinOutcome> PinPlanAsync(
        Guid accountId,
        Guid groupId,
        Guid? scheduleId,
        long expectedGroupRevision,
        CancellationToken cancellationToken);

    Task<GroupPlanArchiveOutcome> ArchivePrivateDraftAsync(
        Guid accountId,
        Guid sessionId,
        Guid scheduleId,
        CancellationToken cancellationToken);
}

public sealed record GroupSavedPlanItem(
    Guid ScheduleId,
    Guid OwnerAccountId,
    string OwnerAlias,
    string GroupName,
    string CreationMode,
    string[] Dates,
    int DayCount,
    int StopCount,
    long SavedRevision,
    DateTimeOffset? SavedAt,
    bool HasUnsavedWorkingChanges,
    bool IsPinned);

public sealed record GroupPlanListRead(
    Guid GroupId,
    long GroupRevision,
    Guid? PinnedScheduleId,
    IReadOnlyList<GroupSavedPlanItem> Items);

public sealed record GroupPlanListOutcome(
    int StatusCode,
    string? Code,
    string? Detail,
    GroupPlanListRead? Value)
{
    public bool IsSuccess => Code is null;
}

public sealed record GroupPlanPinRead(
    Guid GroupId,
    long GroupRevision,
    Guid? PinnedScheduleId,
    bool AlreadyPinned);

public sealed record GroupPlanPinOutcome(
    int StatusCode,
    string? Code,
    string? Detail,
    GroupPlanPinRead? Value,
    long? CurrentGroupRevision = null,
    Guid? CurrentPinnedScheduleId = null)
{
    public bool IsSuccess => Code is null;
}

public sealed record GroupPlanArchiveOutcome(int StatusCode, string? Code, string? Detail)
{
    public bool IsSuccess => Code is null;
}
