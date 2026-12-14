using Domain.Shared;

namespace AITravelPlanner.Application.Graph1;

/// <summary>Daily time window frozen for a planning run.</summary>
public sealed record Graph1DailyWindow(string StartTime, string EndTime);

/// <summary>Minimum planning context available to an authorized worker.</summary>
public sealed record Graph1RunContext(IReadOnlyList<string> Dates, Graph1DailyWindow DailyWindow);

public interface IGraph1RunContextReader
{
    Task<Result<Graph1RunContext>> ReadAsync(
        Guid runId,
        string capability,
        CancellationToken cancellationToken);
}
