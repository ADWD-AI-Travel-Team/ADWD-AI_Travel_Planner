using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AITravelPlanner.Application.Schedules;

/// <summary>Reads the schedule identity of a run for the owner-facing draft view.</summary>
public interface IGraph2ScheduleReader
{
    Task<Graph2ScheduleView?> ReadAsync(Guid runId, CancellationToken cancellationToken);
}

public sealed record Graph2ScheduleView(Guid ScheduleId, long Revision, long? SavedRevision);

/// <summary>
/// Reads the schedule bound to a run's planning session. The schedule is created
/// by the owner's first private draft persist, not by a Graph 2 worker handoff.
/// </summary>
public sealed class Graph2ScheduleReader(AppDbContext dbContext) : IGraph2ScheduleReader
{
    public async Task<Graph2ScheduleView?> ReadAsync(Guid runId, CancellationToken cancellationToken)
    {
        var view = await (from run in dbContext.AgentRuns.AsNoTracking()
                          join schedule in dbContext.Schedules.AsNoTracking()
                              on run.PlanningSessionId equals schedule.PlanningSessionId
                          where run.RunId == runId
                          select new { schedule.ScheduleId, schedule.CurrentRevision, schedule.SavedRevision })
            .SingleOrDefaultAsync(cancellationToken);
        return view is null
            ? null
            : new Graph2ScheduleView(view.ScheduleId, view.CurrentRevision, view.SavedRevision);
    }
}
