using AITravelPlanner.Application.Me;
using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AITravelPlanner.Infrastructure.Social;

public sealed class SafetyService(AppDbContext db, TimeProvider clock) : ISafetyService
{
    public const int MaxBlockMutationsPerHour = 30;
    public const int MaxReportsPerDay = 10;
    public const int MaxReportDetailsLength = 500;

    private static readonly HashSet<string> AllowedTargetTypes = new(StringComparer.Ordinal)
    {
        "member", "post", "comment"
    };

    private static readonly HashSet<string> AllowedReasons = new(StringComparer.Ordinal)
    {
        "harassment", "spam", "impersonation", "inappropriate-content", "safety-concern", "other"
    };

    private static readonly HashSet<string> AllowedDecisions = new(StringComparer.Ordinal)
    {
        "no-action", "remove-content", "suspend-account"
    };

    private readonly Dictionary<Guid, List<DateTimeOffset>> _blockEvents = new();
    private readonly Lock _rateLock = new();

    public async Task<IReadOnlyList<BlockedMemberResponse>> ListBlocksAsync(
        Guid accountId,
        CancellationToken cancellationToken)
    {
        var rows = await db.MemberBlocks.AsNoTracking()
            .Where(block => block.BlockerAccountId == accountId)
            .OrderByDescending(block => block.CreatedAt)
            .Select(block => new BlockedMemberResponse(
                block.BlockedAccountId.ToString("N"),
                string.IsNullOrWhiteSpace(block.Blocked.DisplayName) ? "Member" : block.Blocked.DisplayName,
                block.CreatedAt))
            .ToListAsync(cancellationToken);

        return rows;
    }

    public async Task<int> BlockMemberAsync(
        Guid accountId,
        Guid targetMemberId,
        CancellationToken cancellationToken)
    {
        if (targetMemberId == Guid.Empty || targetMemberId == accountId)
            return 400;

        if (!TryConsumeBlockQuota(accountId, clock.GetUtcNow()))
            return 429;

        var targetExists = await db.Users.AsNoTracking()
            .AnyAsync(user => user.Id == targetMemberId && user.Status == "active", cancellationToken);
        if (!targetExists)
            return 404;

        var existing = await db.MemberBlocks.AsNoTracking()
            .AnyAsync(block => block.BlockerAccountId == accountId && block.BlockedAccountId == targetMemberId, cancellationToken);
        if (existing)
            return 0;

        db.MemberBlocks.Add(new MemberBlock
        {
            BlockerAccountId = accountId,
            BlockedAccountId = targetMemberId,
            CreatedAt = clock.GetUtcNow()
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Concurrent duplicate insert is idempotent.
            var stillExists = await db.MemberBlocks.AsNoTracking()
                .AnyAsync(block => block.BlockerAccountId == accountId && block.BlockedAccountId == targetMemberId, cancellationToken);
            if (!stillExists) throw;
        }

        return 0;
    }

    public async Task<int> UnblockMemberAsync(
        Guid accountId,
        Guid targetMemberId,
        CancellationToken cancellationToken)
    {
        if (targetMemberId == Guid.Empty || targetMemberId == accountId)
            return 400;

        if (!TryConsumeBlockQuota(accountId, clock.GetUtcNow()))
            return 429;

        var existing = await db.MemberBlocks
            .SingleOrDefaultAsync(block => block.BlockerAccountId == accountId && block.BlockedAccountId == targetMemberId, cancellationToken);
        if (existing is null)
            return 0;

        db.MemberBlocks.Remove(existing);
        await db.SaveChangesAsync(cancellationToken);
        return 0;
    }

    public Task<bool> IsMutuallyBlockedAsync(
        Guid accountA,
        Guid accountB,
        CancellationToken cancellationToken)
        => db.MemberBlocks.AsNoTracking().AnyAsync(
            block => (block.BlockerAccountId == accountA && block.BlockedAccountId == accountB)
                || (block.BlockerAccountId == accountB && block.BlockedAccountId == accountA),
            cancellationToken);

    public async Task<HashSet<Guid>> GetBlockedPeerIdsAsync(
        Guid accountId,
        CancellationToken cancellationToken)
    {
        var peers = await db.MemberBlocks.AsNoTracking()
            .Where(block => block.BlockerAccountId == accountId || block.BlockedAccountId == accountId)
            .Select(block => block.BlockerAccountId == accountId ? block.BlockedAccountId : block.BlockerAccountId)
            .ToListAsync(cancellationToken);
        return peers.ToHashSet();
    }

    public async Task<(ReportCreatedResponse? Created, string? DuplicateReportId, int FailureStatus)> CreateReportAsync(
        Guid reporterAccountId,
        CreateReportRequest request,
        CancellationToken cancellationToken)
    {
        var targetType = request.TargetType?.Trim().ToLowerInvariant();
        var reason = request.Reason?.Trim().ToLowerInvariant();
        var details = string.IsNullOrWhiteSpace(request.Details) ? null : request.Details.Trim();

        if (targetType is null || !AllowedTargetTypes.Contains(targetType))
            return (null, null, 400);
        if (reason is null || !AllowedReasons.Contains(reason))
            return (null, null, 400);
        if (details is not null && details.EnumerateRunes().Count() > MaxReportDetailsLength)
            return (null, null, 400);
        if (!Guid.TryParseExact(request.TargetId, "N", out var targetId) && !Guid.TryParse(request.TargetId, out targetId))
            return (null, null, 400);

        var targetExists = await TargetExistsAsync(targetType, targetId, cancellationToken);
        if (!targetExists)
            return (null, null, 404);

        var duplicate = await db.MemberReports.AsNoTracking()
            .Where(report => report.ReporterAccountId == reporterAccountId
                && report.TargetType == targetType
                && report.TargetId == targetId
                && report.Status == "open")
            .Select(report => (Guid?)report.ReportId)
            .SingleOrDefaultAsync(cancellationToken);
        if (duplicate is not null)
            return (null, duplicate.Value.ToString("N"), 409);

        var now = clock.GetUtcNow();
        var recentReports = await db.MemberReports.CountAsync(
            report => report.ReporterAccountId == reporterAccountId && report.CreatedAt >= now.AddHours(-24),
            cancellationToken);
        if (recentReports >= MaxReportsPerDay)
            return (null, null, 429);

        var entity = new MemberReport
        {
            ReportId = Guid.NewGuid(),
            ReporterAccountId = reporterAccountId,
            TargetType = targetType,
            TargetId = targetId,
            Reason = reason,
            Details = details,
            Status = "open",
            CreatedAt = now
        };
        db.MemberReports.Add(entity);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            var existingId = await db.MemberReports.AsNoTracking()
                .Where(report => report.ReporterAccountId == reporterAccountId
                    && report.TargetType == targetType
                    && report.TargetId == targetId
                    && report.Status == "open")
                .Select(report => (Guid?)report.ReportId)
                .SingleOrDefaultAsync(cancellationToken);
            if (existingId is not null)
                return (null, existingId.Value.ToString("N"), 409);
            throw;
        }

        return (new ReportCreatedResponse(entity.ReportId.ToString("N"), entity.Status), null, 0);
    }

    public Task<MemberReportStatusResponse?> GetOwnReportAsync(
        Guid reporterAccountId,
        Guid reportId,
        CancellationToken cancellationToken)
        => db.MemberReports.AsNoTracking()
            .Where(report => report.ReportId == reportId && report.ReporterAccountId == reporterAccountId)
            .Select(report => new MemberReportStatusResponse(
                report.ReportId.ToString("N"),
                report.TargetType,
                report.TargetId.ToString("N"),
                report.Reason,
                report.Status,
                report.CreatedAt,
                report.ResolvedAt))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<AdminReportResponse>> ListAdminReportsAsync(
        string? status,
        int limit,
        CancellationToken cancellationToken)
        => await db.MemberReports.AsNoTracking()
            .Where(report => status == null || report.Status == status)
            .OrderByDescending(report => report.Status == "open")
            .ThenBy(report => report.CreatedAt)
            .Take(limit)
            .Select(report => new AdminReportResponse(
                report.ReportId.ToString("N"),
                report.ReporterAccountId.ToString("N"),
                string.IsNullOrWhiteSpace(report.Reporter.DisplayName) ? "Member" : report.Reporter.DisplayName,
                report.TargetType,
                report.TargetId.ToString("N"),
                report.Reason,
                report.Details,
                report.Status,
                report.CreatedAt,
                report.ResolvedAt,
                report.Resolution == null ? null : report.Resolution.Decision,
                report.Resolution == null ? null : report.Resolution.InternalNote,
                report.Resolution == null ? null : report.Resolution.ResolvedAt))
            .ToListAsync(cancellationToken);

    public async Task<(AdminReportResponse? Report, int FailureStatus)> ResolveReportAsync(
        Guid adminAccountId,
        Guid reportId,
        ResolveReportRequest request,
        CancellationToken cancellationToken)
    {
        var decision = request.Decision?.Trim().ToLowerInvariant();
        var note = request.InternalNote?.Trim();
        if (decision is null || !AllowedDecisions.Contains(decision))
            return (null, 400);
        if (string.IsNullOrWhiteSpace(note) || note.EnumerateRunes().Count() > MaxReportDetailsLength)
            return (null, 400);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var report = await db.MemberReports
            .Include(r => r.Reporter)
            .Include(r => r.Resolution)
            .SingleOrDefaultAsync(r => r.ReportId == reportId, cancellationToken);
        if (report is null)
            return (null, 404);

        if (report.Resolution is not null)
        {
            return report.Resolution.Decision == decision
                ? (MapAdminReport(report), 0)
                : (null, 409);
        }

        var now = clock.GetUtcNow();
        var resolution = new ReportResolution
        {
            ReportId = report.ReportId,
            AdminAccountId = adminAccountId,
            Decision = decision,
            InternalNote = note,
            ResolvedAt = now
        };
        report.Status = "resolved";
        report.ResolvedAt = now;
        report.Resolution = resolution;
        db.ReportResolutions.Add(resolution);

        if (decision == "remove-content")
        {
            if (report.TargetType == "post")
            {
                var post = await db.Posts.SingleOrDefaultAsync(p => p.PostId == report.TargetId, cancellationToken);
                if (post is not null) post.DeletedAt ??= now;
            }
            else if (report.TargetType == "comment")
            {
                var comment = await db.PostComments.SingleOrDefaultAsync(c => c.CommentId == report.TargetId, cancellationToken);
                if (comment is not null) comment.DeletedAt ??= now;
            }
        }
        else if (decision == "suspend-account")
        {
            var targetUserId = report.TargetType switch
            {
                "member" => (Guid?)report.TargetId,
                "post" => await db.Posts.Where(p => p.PostId == report.TargetId).Select(p => (Guid?)p.AccountId).SingleOrDefaultAsync(cancellationToken),
                "comment" => await db.PostComments.Where(c => c.CommentId == report.TargetId).Select(c => (Guid?)c.AccountId).SingleOrDefaultAsync(cancellationToken),
                _ => null
            };
            if (targetUserId is not null)
            {
                var user = await db.Users.SingleOrDefaultAsync(u => u.Id == targetUserId.Value, cancellationToken);
                if (user is not null) user.Status = "suspended";
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (MapAdminReport(report), 0);
    }

    private Task<bool> TargetExistsAsync(string targetType, Guid targetId, CancellationToken cancellationToken)
        => targetType switch
        {
            "member" => db.Users.AsNoTracking().AnyAsync(u => u.Id == targetId && u.Status == "active", cancellationToken),
            "post" => db.Posts.AsNoTracking().AnyAsync(p => p.PostId == targetId && p.DeletedAt == null && p.WithdrawnAt == null, cancellationToken),
            "comment" => db.PostComments.AsNoTracking().AnyAsync(c => c.CommentId == targetId && c.DeletedAt == null, cancellationToken),
            _ => Task.FromResult(false)
        };

    private bool TryConsumeBlockQuota(Guid accountId, DateTimeOffset now)
    {
        var cutoff = now.AddHours(-1);
        lock (_rateLock)
        {
            if (!_blockEvents.TryGetValue(accountId, out var events))
            {
                events = [];
                _blockEvents[accountId] = events;
            }
            events.RemoveAll(timestamp => timestamp < cutoff);
            if (events.Count >= MaxBlockMutationsPerHour)
                return false;
            events.Add(now);
            return true;
        }
    }

    private static AdminReportResponse MapAdminReport(MemberReport report)
        => new(
            report.ReportId.ToString("N"),
            report.ReporterAccountId.ToString("N"),
            string.IsNullOrWhiteSpace(report.Reporter.DisplayName) ? "Member" : report.Reporter.DisplayName,
            report.TargetType,
            report.TargetId.ToString("N"),
            report.Reason,
            report.Details,
            report.Status,
            report.CreatedAt,
            report.ResolvedAt,
            report.Resolution?.Decision,
            report.Resolution?.InternalNote,
            report.Resolution?.ResolvedAt);
}
