namespace AITravelPlanner.Application.Schedules;

/// <summary>One plan/draft row of the manual entry screen (F7 GET /planner).</summary>
public sealed record PlannerListItem(
    Guid ScheduleId,
    string CreationMode,
    Guid GroupId,
    string GroupName,
    long Revision,
    long? SavedRevision,
    bool IsSaved,
    bool IsOwner,
    bool HasUnsavedChanges,
    DateTimeOffset OpenedAt,
    IReadOnlyList<string> Dates,
    int DayCount,
    int StopCount);

/// <summary>The caller's plans and drafts, with the active group.</summary>
public sealed record PlannerListRead(
    IReadOnlyList<PlannerListItem> Items,
    Guid? ActiveGroupId);

/// <summary>One member of the plan's bound group, with the alias used in items.</summary>
public sealed record ScheduleContextMember(
    string TravelerAlias,
    Guid AccountId,
    string DisplayName,
    long? CapVnd,
    bool IsCurrentMember);

/// <summary>Planning context stored on the manual draft's planning session.</summary>
public sealed record ScheduleContextRead(
    Guid ScheduleId,
    string CreationMode,
    Guid GroupId,
    string GroupName,
    long? GroupTotalVnd,
    IReadOnlyList<string> Dates,
    TimeOnly DailyStart,
    TimeOnly DailyEnd,
    string StartingPlaceId,
    IReadOnlyList<ScheduleContextMember> Members);
