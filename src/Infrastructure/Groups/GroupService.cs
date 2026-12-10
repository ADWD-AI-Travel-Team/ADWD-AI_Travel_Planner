using System.Security.Cryptography;
using System.Text.Json;
using AITravelPlanner.Application.Groups;
using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace AITravelPlanner.Infrastructure.Groups;

public sealed class GroupService : IGroupService
{
    private const int MaximumMembers = 8;
    private const long MaximumAmountVnd = 1_000_000_000;
    private const int Unauthorized = 401;
    private const int ForbiddenStatus = 403;
    private const int NotFoundStatus = 404;
    private const int Conflict = 409;
    private const int UnprocessableEntity = 422;
    private const int Created = 201;
    private const int NoContent = 204;
    private static readonly TimeSpan InvitationLifetime = TimeSpan.FromDays(7);
    private static readonly TimeSpan ReceiptLifetime = TimeSpan.FromHours(24);
    private static readonly JsonSerializerOptions ReceiptJsonOptions =
        new(JsonSerializerDefaults.Web);

    private readonly AppDbContext _dbContext;
    private readonly IDataProtector _receiptProtector;
    private readonly IConfiguration _configuration;

    public GroupService(
        AppDbContext dbContext,
        IDataProtectionProvider dataProtectionProvider,
        IConfiguration configuration)
    {
        _dbContext = dbContext;
        _receiptProtector = dataProtectionProvider.CreateProtector(
            "AITravelPlanner.GroupMutationReceipts.v1");
        _configuration = configuration;
    }

    public async Task<GroupOperationResult<GroupDetailDto>> CreateGroupAsync(
        Guid accountId,
        Guid sessionId,
        string? name,
        long totalBudgetVnd,
        GroupMutationContext mutation,
        CancellationToken cancellationToken)
        => await ExecuteMutationAsync(
            accountId,
            sessionId,
            mutation,
            () => Task.FromResult(GroupOperationResult<bool>.Success(true)),
            async () =>
            {
                var trimmedName = name?.Trim() ?? string.Empty;
                if (!IsValidUnicodeLength(trimmedName, 1, 80))
                {
                    return Failure<GroupDetailDto>(
                        UnprocessableEntity,
                        "invalid-name",
                        "The group name must contain 1 to 80 Unicode characters.",
                        errors: [new GroupValidationError(
                            "/name",
                            "The group name must contain 1 to 80 Unicode characters.")]);
                }

                if (!IsValidAmount(totalBudgetVnd))
                    return InvalidAmount<GroupDetailDto>("/totalBudgetVnd");

                var user = await _dbContext.Users
                    .SingleOrDefaultAsync(item => item.Id == accountId, cancellationToken);
                if (user is null || user.Status != "active")
                    return Unauthenticated<GroupDetailDto>();

                var group = new TravelGroup
                {
                    CreatorAccountId = accountId,
                    Name = trimmedName,
                    TotalBudgetVnd = totalBudgetVnd,
                    Revision = 1
                };
                group.Memberships.Add(new GroupMembership
                {
                    GroupId = group.GroupId,
                    AccountId = accountId,
                    CapVnd = null,
                    User = user
                });
                _dbContext.Groups.Add(group);
                await _dbContext.SaveChangesAsync(cancellationToken);

                var created = await LoadGroupAsync(group.GroupId, cancellationToken);
                return GroupOperationResult<GroupDetailDto>.Success(
                    ToDetail(created!, accountId),
                    Created);
            },
            cancellationToken);

    public async Task<GroupOperationResult<GroupListDto>> GetGroupsAsync(
        Guid accountId,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        var session = await GetValidSessionAsync(accountId, sessionId, cancellationToken);
        if (session is null)
            return Unauthenticated<GroupListDto>();

        await ClearInvalidActiveGroupAsync(session, cancellationToken);
        var groups = await _dbContext.Groups
            .AsNoTracking()
            .Where(group => group.Memberships.Any(member => member.AccountId == accountId))
            .Include(group => group.Memberships)
            .OrderByDescending(group => group.CreatedAt)
            .ThenBy(group => group.GroupId)
            .ToArrayAsync(cancellationToken);

        var items = groups.Select(group => ToSummary(
                group,
                accountId,
                group.GroupId == session.ActiveGroupId))
            .ToArray();
        return GroupOperationResult<GroupListDto>.Success(
            new GroupListDto(items, session.ActiveGroupId));
    }

    public async Task<GroupOperationResult<GroupDetailDto>> GetGroupAsync(
        Guid accountId,
        Guid sessionId,
        Guid groupId,
        CancellationToken cancellationToken)
    {
        var session = await GetValidSessionAsync(accountId, sessionId, cancellationToken);
        if (session is null)
            return Unauthenticated<GroupDetailDto>();

        await ClearInvalidActiveGroupAsync(session, cancellationToken);
        var group = await LoadGroupAsync(groupId, cancellationToken);
        if (group is null || !group.Memberships.Any(member => member.AccountId == accountId))
            return NotFound<GroupDetailDto>();

        return GroupOperationResult<GroupDetailDto>.Success(ToDetail(group, accountId));
    }

    public async Task<GroupOperationResult<GroupDetailDto>> UpdateGroupTotalAsync(
        Guid accountId,
        Guid sessionId,
        Guid groupId,
        long totalBudgetVnd,
        long expectedRevision,
        GroupMutationContext mutation,
        CancellationToken cancellationToken)
    {
        TravelGroup? group = null;
        return await ExecuteMutationAsync(
            accountId,
            sessionId,
            mutation,
            async () =>
            {
                group = await LockGroupAsync(groupId, cancellationToken);
                if (group is null || !group.Memberships.Any(member => member.AccountId == accountId))
                    return NotFound<bool>();
                if (group.CreatorAccountId != accountId)
                    return Forbidden<bool>("creator-required");
                return GroupOperationResult<bool>.Success(true);
            },
            async () =>
            {
                if (!IsValidAmount(totalBudgetVnd))
                    return InvalidAmount<GroupDetailDto>("/totalBudgetVnd");
                if (expectedRevision < 1)
                    return InvalidInput<GroupDetailDto>("/expectedRevision");
                if (group!.Revision != expectedRevision)
                {
                    return Failure<GroupDetailDto>(
                        Conflict,
                        "stale-revision",
                        "The group changed after it was loaded.",
                        currentRevision: group.Revision);
                }

                if (group.TotalBudgetVnd != totalBudgetVnd)
                {
                    group.TotalBudgetVnd = totalBudgetVnd;
                    group.Revision++;
                }

                var detail = await LoadGroupAsync(groupId, cancellationToken);
                return GroupOperationResult<GroupDetailDto>.Success(ToDetail(detail!, accountId));
            },
            cancellationToken);
    }

    public async Task<GroupOperationResult<GroupDetailDto>> UpdateOwnCapAsync(
        Guid accountId,
        Guid sessionId,
        Guid groupId,
        long? capVnd,
        long expectedRevision,
        GroupMutationContext mutation,
        CancellationToken cancellationToken)
    {
        TravelGroup? group = null;
        GroupMembership? membership = null;
        return await ExecuteMutationAsync(
            accountId,
            sessionId,
            mutation,
            async () =>
            {
                group = await LockGroupAsync(groupId, cancellationToken);
                if (group is null || !group.Memberships.Any(member => member.AccountId == accountId))
                    return NotFound<bool>();
                membership = group.Memberships.Single(member => member.AccountId == accountId);
                return GroupOperationResult<bool>.Success(true);
            },
            async () =>
            {
                if (capVnd is not null && !IsValidAmount(capVnd.Value))
                    return InvalidAmount<GroupDetailDto>("/capVnd");
                if (expectedRevision < 1)
                    return InvalidInput<GroupDetailDto>("/expectedRevision");
                if (group!.Revision != expectedRevision)
                {
                    return Failure<GroupDetailDto>(
                        Conflict,
                        "stale-revision",
                        "The group changed after it was loaded.",
                        currentRevision: group.Revision);
                }

                if (membership!.CapVnd != capVnd)
                {
                    membership.CapVnd = capVnd;
                    group.Revision++;
                }

                var detail = await LoadGroupAsync(groupId, cancellationToken);
                return GroupOperationResult<GroupDetailDto>.Success(ToDetail(detail!, accountId));
            },
            cancellationToken);
    }

    public async Task<GroupOperationResult<InvitationPreviewDto>> PreviewInvitationAsync(
        string? token,
        CancellationToken cancellationToken)
    {
        if (!TryHashToken(token, out var tokenHash))
            return Failure<InvitationPreviewDto>(
                UnprocessableEntity,
                "invalid-token-format",
                "The invitation token format is invalid.");

        var invitation = await _dbContext.GroupInvitations
            .AsNoTracking()
            .Include(item => item.Group)
            .ThenInclude(group => group.Memberships)
            .SingleOrDefaultAsync(item => item.TokenHash == tokenHash, cancellationToken);
        if (invitation is null
            || invitation.RevokedAt is not null
            || invitation.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            return InvitationUnavailable<InvitationPreviewDto>();
        }

        return GroupOperationResult<InvitationPreviewDto>.Success(
            new InvitationPreviewDto(
                invitation.Group.Name,
                invitation.Group.Memberships.Count,
                MaximumMembers,
                invitation.ExpiresAt,
                invitation.Group.Memberships.Count < MaximumMembers));
    }

    public async Task<GroupOperationResult<InvitationCreatedDto>> CreateOrRotateInvitationAsync(
        Guid accountId,
        Guid sessionId,
        Guid groupId,
        GroupMutationContext mutation,
        CancellationToken cancellationToken)
    {
        TravelGroup? group = null;
        return await ExecuteMutationAsync(
            accountId,
            sessionId,
            mutation,
            async () =>
            {
                group = await LockGroupAsync(groupId, cancellationToken);
                if (group is null || !group.Memberships.Any(member => member.AccountId == accountId))
                    return NotFound<bool>();
                if (group.CreatorAccountId != accountId)
                    return Forbidden<bool>("creator-required");
                return GroupOperationResult<bool>.Success(true);
            },
            async () =>
            {
                if (group!.Memberships.Count >= MaximumMembers)
                {
                    return Failure<InvitationCreatedDto>(
                        Conflict,
                        "group-full",
                        "The group already has the maximum number of members.");
                }

                var now = DateTimeOffset.UtcNow;
                var token = CreateInvitationToken();
                var invitation = new GroupInvitation
                {
                    GroupId = group.GroupId,
                    TokenHash = HashToken(token),
                    CreatedAt = now,
                    ExpiresAt = now.Add(InvitationLifetime)
                };

                var currentInvitations = await _dbContext.GroupInvitations
                    .Where(item => item.GroupId == groupId && item.RevokedAt == null)
                    .ToArrayAsync(cancellationToken);
                foreach (var current in currentInvitations)
                    current.RevokedAt = now;
                _dbContext.GroupInvitations.Add(invitation);

                var invitationUrl = BuildInvitationUrl(token);
                return GroupOperationResult<InvitationCreatedDto>.Success(
                    new InvitationCreatedDto(
                        invitation.InvitationId,
                        invitationUrl,
                        invitation.ExpiresAt),
                    Created);
            },
            cancellationToken);
    }

    public async Task<GroupOperationResult<bool>> RevokeInvitationAsync(
        Guid accountId,
        Guid sessionId,
        Guid groupId,
        GroupMutationContext mutation,
        CancellationToken cancellationToken)
    {
        TravelGroup? group = null;
        return await ExecuteMutationAsync(
            accountId,
            sessionId,
            mutation,
            async () =>
            {
                group = await LockGroupAsync(groupId, cancellationToken);
                if (group is null || !group.Memberships.Any(member => member.AccountId == accountId))
                    return NotFound<bool>();
                if (group.CreatorAccountId != accountId)
                    return Forbidden<bool>("creator-required");
                return GroupOperationResult<bool>.Success(true);
            },
            async () =>
            {
                var now = DateTimeOffset.UtcNow;
                var activeInvitations = await _dbContext.GroupInvitations
                    .Where(item => item.GroupId == groupId && item.RevokedAt == null)
                    .ToArrayAsync(cancellationToken);
                foreach (var invitation in activeInvitations)
                    invitation.RevokedAt = now;
                return GroupOperationResult<bool>.Success(true, NoContent);
            },
            cancellationToken);
    }

    public async Task<GroupOperationResult<GroupDetailDto>> AcceptInvitationAsync(
        Guid accountId,
        Guid sessionId,
        string? token,
        GroupMutationContext mutation,
        CancellationToken cancellationToken)
    {
        if (!TryHashToken(token, out var tokenHash))
            return Failure<GroupDetailDto>(
                UnprocessableEntity,
                "invalid-token-format",
                "The invitation token format is invalid.");

        TravelGroup? group = null;
        GroupInvitation? invitation = null;
        return await ExecuteMutationAsync(
            accountId,
            sessionId,
            mutation,
            async () =>
            {
                invitation = await _dbContext.GroupInvitations
                    .AsNoTracking()
                    .SingleOrDefaultAsync(item => item.TokenHash == tokenHash, cancellationToken);
                if (invitation is null)
                    return InvitationUnavailable<bool>();

                group = await LockGroupAsync(invitation.GroupId, cancellationToken);
                invitation = await _dbContext.GroupInvitations
                    .SingleOrDefaultAsync(item =>
                        item.InvitationId == invitation.InvitationId
                        && item.TokenHash == tokenHash,
                        cancellationToken);
                if (group is null
                    || invitation is null
                    || invitation.RevokedAt is not null
                    || invitation.ExpiresAt <= DateTimeOffset.UtcNow)
                {
                    return InvitationUnavailable<bool>();
                }

                return GroupOperationResult<bool>.Success(true);
            },
            async () =>
            {
                var existingMembership = group!.Memberships
                    .SingleOrDefault(member => member.AccountId == accountId);
                if (existingMembership is not null)
                {
                    var existingDetail = await LoadGroupAsync(group.GroupId, cancellationToken);
                    return GroupOperationResult<GroupDetailDto>.Success(
                        ToDetail(existingDetail!, accountId));
                }

                if (group.Memberships.Count >= MaximumMembers)
                {
                    return Failure<GroupDetailDto>(
                        Conflict,
                        "group-full",
                        "The group already has the maximum number of members.");
                }

                var user = await _dbContext.Users
                    .SingleOrDefaultAsync(item => item.Id == accountId && item.Status == "active",
                        cancellationToken);
                if (user is null)
                    return Unauthenticated<GroupDetailDto>();

                group.Memberships.Add(new GroupMembership
                {
                    GroupId = group.GroupId,
                    AccountId = accountId,
                    CapVnd = null,
                    User = user
                });
                group.Revision++;
                var detail = await LoadGroupAsync(group.GroupId, cancellationToken);
                return GroupOperationResult<GroupDetailDto>.Success(
                    ToDetail(detail!, accountId),
                    Created);
            },
            cancellationToken);
    }

    public async Task<GroupOperationResult<Guid?>> GetActiveGroupAsync(
        Guid accountId,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        var session = await GetValidSessionAsync(accountId, sessionId, cancellationToken);
        if (session is null)
            return Unauthenticated<Guid?>();

        await ClearInvalidActiveGroupAsync(session, cancellationToken);
        return GroupOperationResult<Guid?>.Success(session.ActiveGroupId);
    }

    public async Task<GroupOperationResult<Guid?>> SetActiveGroupAsync(
        Guid accountId,
        Guid sessionId,
        Guid? groupId,
        GroupMutationContext mutation,
        CancellationToken cancellationToken)
    {
        Session? session = null;
        var scopedMutation = mutation with
        {
            OperationScope = $"{mutation.OperationScope}:session:{sessionId:D}"
        };
        return await ExecuteMutationAsync(
            accountId,
            sessionId,
            scopedMutation,
            async () =>
            {
                session = await _dbContext.Sessions.SingleOrDefaultAsync(
                    item => item.Id == sessionId && item.AccountId == accountId,
                    cancellationToken);
                if (session is null)
                    return Unauthenticated<bool>();
                if (groupId is not null
                    && !await _dbContext.GroupMemberships.AnyAsync(
                        member => member.GroupId == groupId && member.AccountId == accountId,
                        cancellationToken))
                {
                    return Failure<bool>(
                        ForbiddenStatus,
                        "active-group-membership-required",
                        "The selected group is unavailable.");
                }

                return GroupOperationResult<bool>.Success(true);
            },
            () =>
            {
                session!.ActiveGroupId = groupId;
                return Task.FromResult(
                    GroupOperationResult<Guid?>.Success(groupId));
            },
            cancellationToken);
    }

    private async Task<GroupOperationResult<T>> ExecuteMutationAsync<T>(
        Guid accountId,
        Guid sessionId,
        GroupMutationContext mutation,
        Func<Task<GroupOperationResult<bool>>> authorize,
        Func<Task<GroupOperationResult<T>>> execute,
        CancellationToken cancellationToken)
    {
        var session = await GetValidSessionAsync(accountId, sessionId, cancellationToken);
        if (session is null)
            return Unauthenticated<T>();
        await ClearInvalidActiveGroupAsync(session, cancellationToken);

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(
            cancellationToken);
        await _dbContext.GroupMutationReceipts
            .Where(item => item.ExpiresAt <= DateTimeOffset.UtcNow)
            .ExecuteDeleteAsync(cancellationToken);
        var authorization = await authorize();
        if (!authorization.IsSuccess)
        {
            await transaction.RollbackAsync(cancellationToken);
            return CopyFailure<T>(authorization);
        }

        var now = DateTimeOffset.UtcNow;
        var receipt = await _dbContext.GroupMutationReceipts
            .SingleOrDefaultAsync(item =>
                item.AccountId == accountId
                && item.OperationScope == mutation.OperationScope
                && item.IdempotencyKey == mutation.IdempotencyKey,
                cancellationToken);
        if (receipt is not null && receipt.ExpiresAt > now)
        {
            if (!CryptographicOperations.FixedTimeEquals(
                receipt.RequestFingerprint,
                mutation.RequestFingerprint))
            {
                await transaction.RollbackAsync(cancellationToken);
                return IdempotencyKeyReused<T>();
            }

            var replay = ReadReceipt<T>(receipt);
            await transaction.CommitAsync(cancellationToken);
            return replay;
        }

        if (receipt is not null)
            _dbContext.GroupMutationReceipts.Remove(receipt);

        var result = await execute();
        if (!result.IsSuccess)
        {
            await transaction.RollbackAsync(cancellationToken);
            return result;
        }

        var serializedResponse = JsonSerializer.SerializeToUtf8Bytes(
            result.Value,
            ReceiptJsonOptions);
        var newReceipt = new GroupMutationReceipt
        {
            AccountId = accountId,
            OperationScope = mutation.OperationScope,
            IdempotencyKey = mutation.IdempotencyKey,
            RequestFingerprint = mutation.RequestFingerprint,
            ResponseStatus = checked((short)result.StatusCode),
            ResponseBodyCiphertext = _receiptProtector.Protect(serializedResponse),
            CreatedAt = now,
            ExpiresAt = now.Add(ReceiptLifetime)
        };
        _dbContext.GroupMutationReceipts.Add(newReceipt);

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch (DbUpdateException exception) when (IsReceiptKeyConflict(exception))
        {
            await transaction.RollbackAsync(cancellationToken);
            _dbContext.ChangeTracker.Clear();
            var concurrentReceipt = await _dbContext.GroupMutationReceipts
                .AsNoTracking()
                .SingleOrDefaultAsync(item =>
                    item.AccountId == accountId
                    && item.OperationScope == mutation.OperationScope
                    && item.IdempotencyKey == mutation.IdempotencyKey
                    && item.ExpiresAt > DateTimeOffset.UtcNow,
                    cancellationToken);
            if (concurrentReceipt is null)
                throw;

            if (!CryptographicOperations.FixedTimeEquals(
                concurrentReceipt.RequestFingerprint,
                mutation.RequestFingerprint))
            {
                return IdempotencyKeyReused<T>();
            }

            return ReadReceipt<T>(concurrentReceipt);
        }
    }

    private async Task<Session?> GetValidSessionAsync(
        Guid accountId,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var session = await _dbContext.Sessions.SingleOrDefaultAsync(
            item => item.Id == sessionId
                && item.AccountId == accountId
                && item.RevokedAt == null
                && item.ExpiresAt > now,
            cancellationToken);
        if (session is null)
            return null;

        return await _dbContext.Users.AnyAsync(
                user => user.Id == accountId && user.Status == "active",
                cancellationToken)
            ? session
            : null;
    }

    private async Task ClearInvalidActiveGroupAsync(
        Session session,
        CancellationToken cancellationToken)
    {
        if (session.ActiveGroupId is null)
            return;

        var membershipExists = await _dbContext.GroupMemberships.AnyAsync(
            member => member.GroupId == session.ActiveGroupId
                && member.AccountId == session.AccountId,
            cancellationToken);
        if (!membershipExists)
        {
            session.ActiveGroupId = null;
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task<TravelGroup?> LockGroupAsync(
        Guid groupId,
        CancellationToken cancellationToken)
    {
        var group = await _dbContext.Groups
            .FromSqlInterpolated(
                $"SELECT * FROM groups WHERE group_id = {groupId} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);
        if (group is null)
            return null;

        await _dbContext.GroupMemberships
            .Include(member => member.User)
            .Where(member => member.GroupId == groupId)
            .LoadAsync(cancellationToken);
        return group;
    }

    private Task<TravelGroup?> LoadGroupAsync(
        Guid groupId,
        CancellationToken cancellationToken)
        => _dbContext.Groups
            .Include(group => group.Memberships)
            .ThenInclude(member => member.User)
            .SingleOrDefaultAsync(group => group.GroupId == groupId, cancellationToken);

    private GroupOperationResult<T> ReadReceipt<T>(GroupMutationReceipt receipt)
    {
        var plaintext = _receiptProtector.Unprotect(receipt.ResponseBodyCiphertext);
        var value = JsonSerializer.Deserialize<T>(plaintext, ReceiptJsonOptions);
        return new GroupOperationResult<T>(
            value,
            receipt.ResponseStatus,
            null,
            null);
    }

    private static GroupOperationResult<T> CopyFailure<T>(GroupOperationResult<bool> result)
        => GroupOperationResult<T>.Failure(
            result.StatusCode,
            result.Code!,
            result.Detail!,
            result.CurrentRevision,
            result.Errors);

    private static bool IsReceiptKeyConflict(DbUpdateException exception)
        => exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "ux_group_mutation_receipts_scope_key"
        };

    private string BuildInvitationUrl(string token)
    {
        var configuredOrigin = _configuration["Auth:FrontendOrigin"];
        if (!Uri.TryCreate(configuredOrigin, UriKind.Absolute, out var origin)
            || origin.Scheme is not ("http" or "https")
            || origin.AbsolutePath != "/"
            || !string.IsNullOrEmpty(origin.Query)
            || !string.IsNullOrEmpty(origin.Fragment))
        {
            throw new InvalidOperationException(
                "Auth:FrontendOrigin must be an absolute HTTP(S) origin.");
        }

        return $"{origin.GetLeftPart(UriPartial.Authority)}/group-invitations#token={token}";
    }

    private static GroupSummaryDto ToSummary(
        TravelGroup group,
        Guid accountId,
        bool isActive)
    {
        var member = group.Memberships.Single(item => item.AccountId == accountId);
        return new GroupSummaryDto(
            group.GroupId,
            group.Name,
            RoleFor(group, accountId),
            group.TotalBudgetVnd,
            member.CapVnd,
            group.Revision,
            group.Memberships.Count,
            IsBudgetReady(group),
            isActive);
    }

    private static GroupDetailDto ToDetail(TravelGroup group, Guid accountId)
    {
        var members = group.Memberships
            .OrderBy(member => member.JoinedAt)
            .ThenBy(member => member.AccountId)
            .Select(member => new GroupMemberDto(
                member.User.DisplayName,
                RoleFor(group, member.AccountId),
                member.CapVnd,
                member.AccountId == accountId))
            .ToArray();
        var currentMember = group.Memberships.Single(member => member.AccountId == accountId);
        var hasUnsetCap = group.Memberships.Any(member => member.CapVnd is null);
        long? lowestCap = hasUnsetCap || group.Memberships.Count == 0
            ? null
            : group.Memberships.Min(member => member.CapVnd!.Value);

        return new GroupDetailDto(
            group.GroupId,
            group.Name,
            RoleFor(group, accountId),
            group.TotalBudgetVnd,
            currentMember.CapVnd,
            group.Revision,
            group.Memberships.Count,
            IsBudgetReady(group),
            group.CreatedAt,
            lowestCap,
            members);
    }

    private static bool IsBudgetReady(TravelGroup group)
        => group.TotalBudgetVnd is not null
            && group.Memberships.Count > 0
            && group.Memberships.All(member => member.CapVnd is not null);

    private static string RoleFor(TravelGroup group, Guid accountId)
        => group.CreatorAccountId == accountId ? "creator" : "member";

    private static bool IsValidAmount(long value)
        => value is >= 0 and <= MaximumAmountVnd;

    private static bool IsValidUnicodeLength(string value, int minimum, int maximum)
    {
        var length = value.EnumerateRunes().Count();
        return length >= minimum && length <= maximum;
    }

    private static string CreateInvitationToken()
        => EncodeInvitationToken(RandomNumberGenerator.GetBytes(32));

    private static string EncodeInvitationToken(byte[] tokenBytes)
        => Convert.ToBase64String(tokenBytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private static bool TryHashToken(string? token, out byte[] tokenHash)
    {
        tokenHash = [];
        if (token is null
            || token.Length != 43
            || token.Any(character =>
                !(char.IsAsciiLetterOrDigit(character) || character is '-' or '_')))
        {
            return false;
        }

        var base64 = token.Replace('-', '+').Replace('_', '/') + "=";
        try
        {
            var bytes = Convert.FromBase64String(base64);
            if (bytes.Length != 32
                || !string.Equals(
                    EncodeInvitationToken(bytes),
                    token,
                    StringComparison.Ordinal))
                return false;

            tokenHash = SHA256.HashData(bytes);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static byte[] HashToken(string token)
        => SHA256.HashData(Convert.FromBase64String(
            token.Replace('-', '+').Replace('_', '/') + "="));

    private static GroupOperationResult<T> Unauthenticated<T>()
        => Failure<T>(
            Unauthorized,
            "authentication-required",
            "A valid enabled session is required.");

    private static GroupOperationResult<T> NotFound<T>()
        => Failure<T>(
            NotFoundStatus,
            "not-found",
            "The requested resource is unavailable.");

    private static GroupOperationResult<T> InvitationUnavailable<T>()
        => Failure<T>(
            NotFoundStatus,
            "invitation-unavailable",
            "The invitation is unavailable.");

    private static GroupOperationResult<T> Forbidden<T>(string code)
        => Failure<T>(
            ForbiddenStatus,
            code,
            "The requested action is not permitted.");

    private static GroupOperationResult<T> IdempotencyKeyReused<T>()
        => Failure<T>(
            Conflict,
            "idempotency-key-reused",
            "This idempotency key was already used for a different request.");

    private static GroupOperationResult<T> InvalidAmount<T>(string pointer)
        => Failure<T>(
            UnprocessableEntity,
            "invalid-amount",
            "The amount must be a whole VND value from 0 through 1,000,000,000.",
            errors: [new GroupValidationError(
                pointer,
                "The amount must be a whole VND value from 0 through 1,000,000,000.")]);

    private static GroupOperationResult<T> InvalidInput<T>(string pointer)
        => Failure<T>(
            UnprocessableEntity,
            "invalid-input",
            "The request contains an invalid value.",
            errors: [new GroupValidationError(pointer, "The value must be positive.")]);

    private static GroupOperationResult<T> Failure<T>(
        int statusCode,
        string code,
        string detail,
        long? currentRevision = null,
        IReadOnlyList<GroupValidationError>? errors = null)
        => GroupOperationResult<T>.Failure(
            statusCode,
            code,
            detail,
            currentRevision,
            errors);
}
