namespace AITravelPlanner.Application.Schedules;

/// <summary>Context for a manually created private draft, without an agent run.</summary>
public sealed record ManualDraftCreateRequest(
    Guid GroupId,
    IReadOnlyList<string> Dates,
    TimeOnly DailyStart,
    TimeOnly DailyEnd,
    string? StartingPlaceId);

/// <summary>One item allocation at a stop, for one member of the bound group.</summary>
public sealed record SaveItem(string ItemId, string TravelerAlias, int Quantity);

/// <summary>One stop of the owner-reviewed schedule, in submitted order.</summary>
public sealed record SaveStop(string PlaceId, string StartTime, string EndTime, IReadOnlyList<SaveItem> Items);

public sealed record SaveDay(string Date, IReadOnlyList<SaveStop> Stops);

public sealed record SaveRequest(
    long Revision,
    IReadOnlyList<SaveDay> Days,
    IReadOnlyList<string> RemovedPinnedPlaceIds);

/// <summary>One backend-detected V1-V5 violation, in rule and schedule order.</summary>
public sealed record SaveViolation(string Rule, string Code, string Message, string? PlaceId = null);

public sealed record SaveMemberCost(string TravelerAlias, long TotalVnd);

public sealed record SaveResult(
    Guid ScheduleId,
    long Revision,
    long SavedRevision,
    long GroupTotalVnd,
    IReadOnlyList<SaveMemberCost> Members,
    DateTimeOffset SavedAt);

public sealed record SaveOutcome(
    SaveResult? Result,
    int StatusCode,
    string? Code,
    string? Detail,
    IReadOnlyList<SaveViolation> Violations,
    long? CurrentRevision = null)
{
    public bool IsSuccess => Code is null;

    public static SaveOutcome Success(SaveResult result, int statusCode)
        => new(result, statusCode, null, null, []);

    public static SaveOutcome Failure(
        int statusCode,
        string code,
        string detail,
        IReadOnlyList<SaveViolation>? violations = null,
        long? currentRevision = null)
        => new(null, statusCode, code, detail, violations ?? [], currentRevision);
}

public interface IScheduleSave
{
    Task<SaveOutcome> SaveAsync(
        Guid accountId,
        Guid sessionId,
        Guid scheduleId,
        Guid mutationId,
        SaveRequest request,
        CancellationToken cancellationToken);
}
