namespace AITravelPlanner.Application.Schedules;

/// <summary>Stores a Graph 2 itinerary as the run's private schedule revision.</summary>
public interface IGraph2DraftHandoff
{
    Task<HandoffOutcome> HandoffAsync(
        Guid runId,
        string capability,
        HandoffRequest request,
        CancellationToken cancellationToken);
}

public sealed record HandoffRequest(
    string Status,
    string? Warning,
    IReadOnlyList<SaveDay> Days,
    long ToolCalls,
    long RepairRounds,
    long ActiveExecutionMs);

public sealed record HandoffOutcome(
    Guid? ScheduleId,
    long? Revision,
    int StatusCode,
    string? Code,
    string? Detail)
{
    public bool IsSuccess => Code is null;

    public static HandoffOutcome Success(Guid scheduleId, long revision)
        => new(scheduleId, revision, 200, null, null);

    public static HandoffOutcome Failure(int statusCode, string code, string detail)
        => new(null, null, statusCode, code, detail);
}

/// <summary>Reads the schedule identity of a run for the owner-facing draft view.</summary>
public interface IGraph2ScheduleReader
{
    Task<Graph2ScheduleView?> ReadAsync(Guid runId, CancellationToken cancellationToken);
}

public sealed record Graph2ScheduleView(Guid ScheduleId, long Revision, long? SavedRevision);
