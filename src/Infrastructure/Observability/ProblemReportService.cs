using AITravelPlanner.Application.Me;
using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AITravelPlanner.Infrastructure.Observability;

public sealed class ProblemReportService(AppDbContext db, TimeProvider clock) : IProblemReportService
{
    private static readonly HashSet<string> AllowedReasons = new(StringComparer.Ordinal)
    {
        "closed", "wrong-price", "too-far", "not-suitable"
    };

    public async Task<(ProblemReportResponse? Report, int FailureStatus)> CreateAsync(
        Guid accountId,
        CreateProblemReportRequest request,
        CancellationToken cancellationToken)
    {
        var reason = request.Reason?.Trim().ToLowerInvariant();
        var placeId = request.PlaceId?.Trim();
        var note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();

        if (reason is null || !AllowedReasons.Contains(reason))
            return (null, 400);
        if (string.IsNullOrEmpty(placeId) || placeId.Length > 64)
            return (null, 400);
        if (note is not null && note.EnumerateRunes().Count() > 500)
            return (null, 400);
        if (!Guid.TryParse(request.RunId, out var runId) || runId == Guid.Empty)
            return (null, 400);

        Guid? scheduleId = null;
        if (!string.IsNullOrWhiteSpace(request.ScheduleId))
        {
            if (!Guid.TryParse(request.ScheduleId, out var parsedScheduleId) || parsedScheduleId == Guid.Empty)
                return (null, 400);
            scheduleId = parsedScheduleId;
        }

        var runExists = await db.AgentRuns.AsNoTracking()
            .AnyAsync(run => run.RunId == runId, cancellationToken);
        if (!runExists)
            return (null, 404);

        var entity = new ProblemReport
        {
            ProblemReportId = Guid.NewGuid(),
            AccountId = accountId,
            RunId = runId,
            ScheduleId = scheduleId,
            PlaceId = placeId,
            Reason = reason,
            Note = note,
            CreatedAt = clock.GetUtcNow()
        };

        db.ProblemReports.Add(entity);
        await db.SaveChangesAsync(cancellationToken);

        return (Map(entity), 0);
    }

    public async Task<IReadOnlyList<ProblemReportResponse>> ListMineAsync(
        Guid accountId,
        CancellationToken cancellationToken)
        => await db.ProblemReports.AsNoTracking()
            .Where(r => r.AccountId == accountId)
            .OrderByDescending(r => r.CreatedAt)
            .Take(50)
            .Select(r => new ProblemReportResponse(
                r.ProblemReportId.ToString("N"),
                r.RunId.ToString("D"),
                r.PlaceId,
                r.Reason,
                r.ScheduleId.HasValue ? r.ScheduleId.Value.ToString("D") : null,
                r.Note,
                r.CreatedAt,
                $"{{runId=\"{r.RunId:D}\"}}"))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ProblemReportResponse>> ListAllAsync(
        int limit,
        CancellationToken cancellationToken)
        => await db.ProblemReports.AsNoTracking()
            .OrderByDescending(r => r.CreatedAt)
            .Take(limit)
            .Select(r => new ProblemReportResponse(
                r.ProblemReportId.ToString("N"),
                r.RunId.ToString("D"),
                r.PlaceId,
                r.Reason,
                r.ScheduleId.HasValue ? r.ScheduleId.Value.ToString("D") : null,
                r.Note,
                r.CreatedAt,
                $"{{runId=\"{r.RunId:D}\"}}"))
            .ToListAsync(cancellationToken);

    private static ProblemReportResponse Map(ProblemReport entity)
        => new(
            entity.ProblemReportId.ToString("N"),
            entity.RunId.ToString("D"),
            entity.PlaceId,
            entity.Reason,
            entity.ScheduleId?.ToString("D"),
            entity.Note,
            entity.CreatedAt,
            $"{{runId=\"{entity.RunId:D}\"}}");
}
