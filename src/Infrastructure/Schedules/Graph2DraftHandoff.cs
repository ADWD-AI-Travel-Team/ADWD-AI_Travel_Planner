using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AITravelPlanner.Application.Schedules;
using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AITravelPlanner.Infrastructure.Schedules;

/// <summary>
/// Stores a finished Graph 2 itinerary as the run's private schedule revision.
/// It never publishes: saved_revision stays null until the owner's F6 Save.
/// </summary>
public sealed class Graph2DraftHandoff(AppDbContext dbContext) : IGraph2DraftHandoff, IGraph2ScheduleReader
{
    public async Task<HandoffOutcome> HandoffAsync(
        Guid runId,
        string capability,
        HandoffRequest request,
        CancellationToken cancellationToken)
    {
        dbContext.ChangeTracker.Clear();
        var run = await dbContext.AgentRuns.AsNoTracking()
            .Include(item => item.PlanningSession)
            .SingleOrDefaultAsync(item => item.RunId == runId, cancellationToken);
        if (run is null)
            return HandoffOutcome.Failure(404, "internal-run-not-found", "The run is unavailable.");
        var suppliedHash = SHA256.HashData(Encoding.UTF8.GetBytes(capability));
        if (run.WorkerCapabilityHash is not { Length: 32 } storedHash
            || !CryptographicOperations.FixedTimeEquals(storedHash, suppliedHash))
            return HandoffOutcome.Failure(403, "run-capability-invalid", "The run capability is invalid.");
        if (run.Status != "candidates_confirmed")
            return HandoffOutcome.Failure(409, "lease-not-current", "The run is not ready for a draft.");

        var daysJson = JsonSerializer.Serialize(request.Days);
        var contentHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(daysJson)));
        var schedule = await dbContext.Schedules
            .FromSqlInterpolated(
                $"SELECT * FROM schedules WHERE planning_session_id = {run.PlanningSessionId} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);
        if (schedule is null)
        {
            schedule = new Schedule { PlanningSessionId = run.PlanningSessionId };
            dbContext.Schedules.Add(schedule);
            dbContext.ScheduleRevisions.Add(new ScheduleRevision
            {
                ScheduleId = schedule.ScheduleId,
                Revision = 1,
                Days = daysJson,
                RemovedPinnedPlaceIds = "[]",
                ContentHash = contentHash,
                EditedByAccountId = run.PlanningSession.OwnerAccountId,
                Preview = JsonSerializer.Serialize(new
                {
                    status = request.Status,
                    warning = request.Warning,
                    toolCalls = request.ToolCalls,
                    repairRounds = request.RepairRounds,
                    activeExecutionMs = request.ActiveExecutionMs
                })
            });
            await dbContext.SaveChangesAsync(cancellationToken);
            return HandoffOutcome.Success(schedule.ScheduleId, 1);
        }

        if (schedule.SavedRevision == schedule.CurrentRevision)
            return HandoffOutcome.Failure(409, "draft-already-saved", "The schedule is already saved.");
        var existing = await dbContext.ScheduleRevisions.AsNoTracking()
            .Where(item => item.ScheduleId == schedule.ScheduleId && item.ContentHash == contentHash)
            .Select(item => (long?)item.Revision)
            .FirstOrDefaultAsync(cancellationToken);
        if (existing is { } storedRevision)
            return HandoffOutcome.Success(schedule.ScheduleId, storedRevision);

        var next = schedule.CurrentRevision + 1;
        dbContext.ScheduleRevisions.Add(new ScheduleRevision
        {
            ScheduleId = schedule.ScheduleId,
            Revision = next,
            Days = daysJson,
            RemovedPinnedPlaceIds = "[]",
            ContentHash = contentHash,
            EditedByAccountId = run.PlanningSession.OwnerAccountId,
            Preview = JsonSerializer.Serialize(new
            {
                status = request.Status,
                warning = request.Warning,
                toolCalls = request.ToolCalls,
                repairRounds = request.RepairRounds,
                activeExecutionMs = request.ActiveExecutionMs
            })
        });
        schedule.CurrentRevision = next;
        schedule.UpdatedAt = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        return HandoffOutcome.Success(schedule.ScheduleId, next);
    }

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
