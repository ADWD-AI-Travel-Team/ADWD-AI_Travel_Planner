using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AITravelPlanner.Application.Groups;
using AITravelPlanner.Application.Me;
using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AITravelPlanner.Infrastructure.Social;

public sealed class CompanionService(
    AppDbContext db,
    ISafetyService safety,
    ICompanionMatchScorer scorer,
    IGroupService groupService,
    TimeProvider clock) : ICompanionService
{
    public const int MaxDiscoveryRequestsPerMinute = 10;
    public const int MaxCandidatesPerPage = 20;

    private readonly Dictionary<Guid, List<DateTimeOffset>> _discoveryEvents = new();
    private readonly Lock _rateLock = new();

    public async Task<CompanionDiscoverySettingResponse> GetDiscoverySettingAsync(
        Guid accountId,
        CancellationToken cancellationToken)
    {
        var optedIn = await db.CompanionDiscoverySettings.AsNoTracking()
            .Where(s => s.AccountId == accountId)
            .Select(s => (bool?)s.OptedIn)
            .SingleOrDefaultAsync(cancellationToken);

        return new CompanionDiscoverySettingResponse(optedIn ?? false);
    }

    public async Task<CompanionDiscoverySettingResponse> SetDiscoverySettingAsync(
        Guid accountId,
        bool optedIn,
        CancellationToken cancellationToken)
    {
        var setting = await db.CompanionDiscoverySettings
            .SingleOrDefaultAsync(s => s.AccountId == accountId, cancellationToken);
        var now = clock.GetUtcNow();
        if (setting is null)
        {
            setting = new CompanionDiscoverySetting
            {
                AccountId = accountId,
                OptedIn = optedIn,
                UpdatedAt = now
            };
            db.CompanionDiscoverySettings.Add(setting);
        }
        else
        {
            setting.OptedIn = optedIn;
            setting.UpdatedAt = now;
        }

        await db.SaveChangesAsync(cancellationToken);
        return new CompanionDiscoverySettingResponse(setting.OptedIn);
    }

    public async Task<(CompanionDiscoveryResponse? Response, int FailureStatus)> DiscoverAsync(
        Guid accountId,
        int limit,
        CancellationToken cancellationToken)
    {
        if (limit is < 1 or > MaxCandidatesPerPage)
            return (null, 400);

        if (!TryConsumeDiscoveryQuota(accountId, clock.GetUtcNow()))
            return (null, 429);

        var callerOptedIn = await IsOptedInAsync(accountId, cancellationToken);
        if (!callerOptedIn)
            return (null, 409);

        var requesterInterestsRaw = await db.Users.AsNoTracking()
            .Where(u => u.Id == accountId && u.Status == "active")
            .Select(u => u.Interests)
            .SingleOrDefaultAsync(cancellationToken);
        var requesterInterests = ExtractInterests(requesterInterestsRaw);

        var blockedPeers = await safety.GetBlockedPeerIdsAsync(accountId, cancellationToken);

        var candidateRows = await db.CompanionDiscoverySettings.AsNoTracking()
            .Where(s => s.OptedIn && s.AccountId != accountId && s.Account.Status == "active")
            .OrderBy(s => s.AccountId)
            .Select(s => new
            {
                s.AccountId,
                DisplayName = s.Account.DisplayName,
                Interests = s.Account.Interests
            })
            .ToListAsync(cancellationToken);

        var eligible = candidateRows
            .Where(c => !blockedPeers.Contains(c.AccountId))
            .Take(limit)
            .ToList();

        if (eligible.Count == 0)
            return (new CompanionDiscoveryResponse([], null), 0);

        var scoresByAccount = new Dictionary<Guid, int>();
        var toScore = new List<(Guid AccountId, int Index, IReadOnlyList<string> Interests)>();

        for (var i = 0; i < eligible.Count; i++)
        {
            var candidate = eligible[i];
            var interests = ExtractInterests(candidate.Interests);
            if (requesterInterests.Count == 0 || interests.Count == 0)
            {
                scoresByAccount[candidate.AccountId] = 0;
            }
            else
            {
                toScore.Add((candidate.AccountId, toScore.Count, interests));
            }
        }

        if (toScore.Count > 0)
        {
            var modelInput = toScore
                .Select(item => new MatchScoreCandidate(item.Index, requesterInterests, item.Interests))
                .ToList();

            var scored = await scorer.ScoreAsync(modelInput, cancellationToken);
            if (scored is null || scored.Count != toScore.Count)
                return (null, 503);

            var indexMap = toScore.ToDictionary(item => item.Index, item => item.AccountId);
            foreach (var result in scored)
            {
                if (!indexMap.TryGetValue(result.CandidateIndex, out var candidateId))
                    return (null, 503);
                scoresByAccount[candidateId] = result.MatchScore;
            }
        }

        // Recheck opt-in and mutual blocks immediately before returning.
        if (!await IsOptedInAsync(accountId, cancellationToken))
            return (null, 409);

        var recheckedBlocked = await safety.GetBlockedPeerIdsAsync(accountId, cancellationToken);
        var recheckedOptedIn = (await db.CompanionDiscoverySettings.AsNoTracking()
            .Where(s => s.OptedIn && eligible.Select(e => e.AccountId).Contains(s.AccountId))
            .Select(s => s.AccountId)
            .ToListAsync(cancellationToken)).ToHashSet();

        var sentInterests = (await db.CompanionInterests.AsNoTracking()
            .Where(i => i.SenderAccountId == accountId)
            .Select(i => i.TargetAccountId)
            .ToListAsync(cancellationToken)).ToHashSet();

        var receivedInterests = (await db.CompanionInterests.AsNoTracking()
            .Where(i => i.TargetAccountId == accountId)
            .Select(i => i.SenderAccountId)
            .ToListAsync(cancellationToken)).ToHashSet();

        var items = eligible
            .Where(c => recheckedOptedIn.Contains(c.AccountId) && !recheckedBlocked.Contains(c.AccountId))
            .Select(c =>
            {
                var iLiked = sentInterests.Contains(c.AccountId);
                var theyLiked = receivedInterests.Contains(c.AccountId);
                var status = iLiked && theyLiked ? "matched" : iLiked ? "pending" : "none";
                return new CompanionCardResponse(
                    c.AccountId.ToString("N"),
                    string.IsNullOrWhiteSpace(c.DisplayName) ? "Member" : c.DisplayName,
                    ExtractInterests(c.Interests),
                    scoresByAccount.GetValueOrDefault(c.AccountId, 0),
                    status);
            })
            .OrderByDescending(c => c.MatchScore)
            .ThenBy(c => c.MemberId, StringComparer.Ordinal)
            .ToList();

        return (new CompanionDiscoveryResponse(items, null), 0);
    }

    public async Task<(CompanionInterestResponse? Response, int FailureStatus)> ExpressInterestAsync(
        Guid accountId,
        Guid targetMemberId,
        CancellationToken cancellationToken)
    {
        if (targetMemberId == Guid.Empty || targetMemberId == accountId)
            return (null, 400);

        if (!await IsOptedInAsync(accountId, cancellationToken))
            return (null, 409);

        var targetEligible = await db.CompanionDiscoverySettings.AsNoTracking()
            .AnyAsync(s => s.AccountId == targetMemberId && s.OptedIn && s.Account.Status == "active", cancellationToken);
        if (!targetEligible || await safety.IsMutuallyBlockedAsync(accountId, targetMemberId, cancellationToken))
            return (null, 404);

        var exists = await db.CompanionInterests.AsNoTracking()
            .AnyAsync(i => i.SenderAccountId == accountId && i.TargetAccountId == targetMemberId, cancellationToken);
        if (!exists)
        {
            db.CompanionInterests.Add(new CompanionInterest
            {
                SenderAccountId = accountId,
                TargetAccountId = targetMemberId,
                CreatedAt = clock.GetUtcNow()
            });
            await db.SaveChangesAsync(cancellationToken);
        }

        var isMutual = await db.CompanionInterests.AsNoTracking()
            .AnyAsync(i => i.SenderAccountId == targetMemberId && i.TargetAccountId == accountId, cancellationToken);

        return (new CompanionInterestResponse(targetMemberId.ToString("N"), isMutual ? "matched" : "pending"), 0);
    }

    public async Task<int> WithdrawInterestAsync(
        Guid accountId,
        Guid targetMemberId,
        CancellationToken cancellationToken)
    {
        if (targetMemberId == Guid.Empty || targetMemberId == accountId)
            return 400;

        var existing = await db.CompanionInterests
            .SingleOrDefaultAsync(i => i.SenderAccountId == accountId && i.TargetAccountId == targetMemberId, cancellationToken);
        if (existing is not null)
        {
            db.CompanionInterests.Remove(existing);
            await db.SaveChangesAsync(cancellationToken);
        }
        return 0;
    }

    public async Task<(CompanionMatchesResponse? Response, int FailureStatus)> ListMatchesAsync(
        Guid accountId,
        CancellationToken cancellationToken)
    {
        if (!await IsOptedInAsync(accountId, cancellationToken))
            return (null, 409);

        var blocked = await safety.GetBlockedPeerIdsAsync(accountId, cancellationToken);

        var sent = await db.CompanionInterests.AsNoTracking()
            .Where(i => i.SenderAccountId == accountId)
            .Select(i => new { i.TargetAccountId, i.CreatedAt })
            .ToListAsync(cancellationToken);

        var received = await db.CompanionInterests.AsNoTracking()
            .Where(i => i.TargetAccountId == accountId)
            .Select(i => new { i.SenderAccountId, i.CreatedAt })
            .ToListAsync(cancellationToken);

        var sentMap = sent.ToDictionary(x => x.TargetAccountId, x => x.CreatedAt);
        var mutualIds = received
            .Where(x => sentMap.ContainsKey(x.SenderAccountId) && !blocked.Contains(x.SenderAccountId))
            .ToDictionary(
                x => x.SenderAccountId,
                x => x.CreatedAt > sentMap[x.SenderAccountId] ? x.CreatedAt : sentMap[x.SenderAccountId]);

        if (mutualIds.Count == 0)
            return (new CompanionMatchesResponse([]), 0);

        var idList = mutualIds.Keys.ToList();
        var eligiblePeers = await db.CompanionDiscoverySettings.AsNoTracking()
            .Where(s => s.OptedIn && s.Account.Status == "active" && idList.Contains(s.AccountId))
            .Select(s => new
            {
                s.AccountId,
                s.Account.DisplayName,
                s.Account.Interests
            })
            .ToListAsync(cancellationToken);

        var eligibleIds = eligiblePeers.Select(p => p.AccountId).ToList();
        var invites = await db.CompanionGroupInvitations.AsNoTracking()
            .Where(inv => (inv.SenderAccountId == accountId && eligibleIds.Contains(inv.TargetAccountId))
                || (inv.TargetAccountId == accountId && eligibleIds.Contains(inv.SenderAccountId)))
            .OrderByDescending(inv => inv.CreatedAt)
            .ToListAsync(cancellationToken);

        var items = eligiblePeers
            .Select(peer => new CompanionMatchResponse(
                peer.AccountId.ToString("N"),
                string.IsNullOrWhiteSpace(peer.DisplayName) ? "Member" : peer.DisplayName,
                ExtractInterests(peer.Interests),
                mutualIds[peer.AccountId],
                invites
                    .Where(inv => (inv.SenderAccountId == accountId && inv.TargetAccountId == peer.AccountId)
                        || (inv.SenderAccountId == peer.AccountId && inv.TargetAccountId == accountId))
                    .Select(inv => new CompanionGroupInviteItemResponse(
                        inv.InviteId.ToString("N"),
                        inv.GroupId.ToString(),
                        inv.GroupName,
                        inv.InvitationUrl,
                        inv.ExpiresAt,
                        inv.CreatedAt,
                        inv.SenderAccountId == accountId))
                    .ToList()))
            .OrderByDescending(m => m.MatchedAt)
            .ToList();

        return (new CompanionMatchesResponse(items), 0);
    }

    public async Task<(CompanionGroupInviteItemResponse? Invite, int FailureStatus, string? ErrorDetail)> SendGroupInvitationAsync(
        Guid accountId,
        Guid sessionId,
        Guid targetMemberId,
        Guid groupId,
        Guid idempotencyKey,
        CancellationToken cancellationToken)
    {
        if (targetMemberId == Guid.Empty || targetMemberId == accountId || groupId == Guid.Empty)
            return (null, 400, "Choose a valid matched companion and travel group.");

        if (!await IsOptedInAsync(accountId, cancellationToken))
            return (null, 409, "Opt in to companion discovery first.");

        var targetEligible = await db.CompanionDiscoverySettings.AsNoTracking()
            .AnyAsync(s => s.AccountId == targetMemberId && s.OptedIn && s.Account.Status == "active", cancellationToken);
        if (!targetEligible || await safety.IsMutuallyBlockedAsync(accountId, targetMemberId, cancellationToken))
            return (null, 404, "This companion is unavailable.");

        var iSent = await db.CompanionInterests.AsNoTracking()
            .AnyAsync(i => i.SenderAccountId == accountId && i.TargetAccountId == targetMemberId, cancellationToken);
        var theySent = await db.CompanionInterests.AsNoTracking()
            .AnyAsync(i => i.SenderAccountId == targetMemberId && i.TargetAccountId == accountId, cancellationToken);
        if (!iSent || !theySent)
            return (null, 409, "You can only invite a companion after a mutual match.");

        var groupResult = await groupService.GetGroupAsync(accountId, sessionId, groupId, cancellationToken);
        if (!groupResult.IsSuccess || groupResult.Value is null)
            return (null, groupResult.StatusCode, groupResult.Detail ?? "Travel group unavailable.");

        var fingerprint = SHA256.HashData(
            Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { groupId, targetMemberId })));
        var mutation = new GroupMutationContext(
            idempotencyKey,
            $"POST:/groups/{groupId}/invitations",
            fingerprint);

        var inviteResult = await groupService.CreateOrRotateInvitationAsync(
            accountId,
            sessionId,
            groupId,
            mutation,
            cancellationToken);
        if (!inviteResult.IsSuccess || inviteResult.Value is null)
            return (null, inviteResult.StatusCode, inviteResult.Detail ?? "Could not create group invitation.");

        var record = new CompanionGroupInvitation
        {
            InviteId = Guid.NewGuid(),
            SenderAccountId = accountId,
            TargetAccountId = targetMemberId,
            GroupId = groupId,
            GroupName = groupResult.Value.Name,
            InvitationUrl = inviteResult.Value.InvitationUrl,
            ExpiresAt = inviteResult.Value.ExpiresAt,
            CreatedAt = clock.GetUtcNow()
        };
        db.CompanionGroupInvitations.Add(record);
        await db.SaveChangesAsync(cancellationToken);

        return (new CompanionGroupInviteItemResponse(
            record.InviteId.ToString("N"),
            record.GroupId.ToString(),
            record.GroupName,
            record.InvitationUrl,
            record.ExpiresAt,
            record.CreatedAt,
            SentByMe: true), 0, null);
    }

    private Task<bool> IsOptedInAsync(Guid accountId, CancellationToken cancellationToken)
        => db.CompanionDiscoverySettings.AsNoTracking()
            .AnyAsync(s => s.AccountId == accountId && s.OptedIn, cancellationToken);

    private bool TryConsumeDiscoveryQuota(Guid accountId, DateTimeOffset now)
    {
        var cutoff = now.AddMinutes(-1);
        lock (_rateLock)
        {
            if (!_discoveryEvents.TryGetValue(accountId, out var events))
            {
                events = [];
                _discoveryEvents[accountId] = events;
            }
            events.RemoveAll(timestamp => timestamp < cutoff);
            if (events.Count >= MaxDiscoveryRequestsPerMinute)
                return false;
            events.Add(now);
            return true;
        }
    }

    private static IReadOnlyList<string> ExtractInterests(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Array)
            return [];

        var list = new List<string>();
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                var value = item.GetString()?.Trim();
                if (!string.IsNullOrEmpty(value))
                    list.Add(value);
            }
        }
        return list;
    }
}
