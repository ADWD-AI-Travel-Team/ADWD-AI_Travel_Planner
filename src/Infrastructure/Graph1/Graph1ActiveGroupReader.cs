using System.Data;
using System.Text.Json;
using AITravelPlanner.Application.Graph1;
using Domain.Entities;
using Domain.Shared;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace AITravelPlanner.Infrastructure.Graph1;

public sealed class Graph1ActiveGroupReader(AppDbContext dbContext) : IGraph1ActiveGroupReader
{
    private static readonly Error Unauthenticated = new(
        "https://ai-travel.example/problems/unauthenticated",
        "A valid enabled session is required.",
        "Authentication required");

    public async Task<Result<TravelGroup>> ReadForCreationAsync(
        Guid accountId,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        var transaction = dbContext.Database.CurrentTransaction;
        if (transaction is null
            || transaction.GetDbTransaction().IsolationLevel is not
                (IsolationLevel.RepeatableRead or IsolationLevel.Serializable))
        {
            throw new InvalidOperationException(
                "A repeatable-read or serializable transaction is required for Graph 1 context.");
        }

        var now = DateTimeOffset.UtcNow;
        var session = await dbContext.Sessions.AsNoTracking()
            .Where(item => item.Id == sessionId
                && item.AccountId == accountId
                && item.RevokedAt == null
                && item.ExpiresAt > now
                && item.User.Status == "active")
            .Select(item => new { item.ActiveGroupId })
            .SingleOrDefaultAsync(cancellationToken);
        if (session is null)
            return Result.Failure<TravelGroup>(Unauthenticated);

        var group = session.ActiveGroupId is null
            ? null
            : await dbContext.Groups.AsNoTracking()
                .Include(item => item.Memberships)
                .SingleOrDefaultAsync(item => item.GroupId == session.ActiveGroupId, cancellationToken);
        var validation = Graph1GroupValidator.Validate(accountId, group);
        return validation.IsFailure
            ? Result.Failure<TravelGroup>(validation.Error)
            : Result.Success(group!);
    }

    public async Task<Result<Graph1CreationContext>> ReadContextForCreationAsync(
        Guid accountId,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        var groupResult = await ReadForCreationAsync(accountId, sessionId, cancellationToken);
        if (groupResult.IsFailure)
            return Result.Failure<Graph1CreationContext>(groupResult.Error);

        var group = groupResult.Value;
        var memberships = group.Memberships.OrderBy(member => member.AccountId).ToArray();
        var accountIds = memberships.Select(member => member.AccountId).ToArray();
        var users = await dbContext.Users.AsNoTracking()
            .Where(user => accountIds.Contains(user.Id))
            .Select(user => new { user.Id, user.Interests })
            .ToDictionaryAsync(user => user.Id, cancellationToken);
        var visits = await dbContext.CheckIns.AsNoTracking()
            .Where(checkIn => accountIds.Contains(checkIn.AccountId) && checkIn.DeletedAt == null)
            .Select(checkIn => new { checkIn.AccountId, checkIn.Place.SourcePlaceId })
            .ToArrayAsync(cancellationToken);

        var members = new List<Graph1MemberSnapshot>(memberships.Length);
        for (var index = 0; index < memberships.Length; index++)
        {
            var membership = memberships[index];
            if (!users.TryGetValue(membership.AccountId, out var user)
                || user.Interests.ValueKind != JsonValueKind.Array
                || user.Interests.EnumerateArray().Any(interest => interest.ValueKind != JsonValueKind.String))
            {
                throw new InvalidOperationException("The group contains an unavailable or invalid profile.");
            }

            var interests = user.Interests.EnumerateArray().Select(interest => interest.GetString()!).ToArray();
            var visited = visits.Where(visit => visit.AccountId == membership.AccountId)
                .Select(visit => visit.SourcePlaceId)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(placeId => placeId, StringComparer.Ordinal)
                .ToArray();
            members.Add(new Graph1MemberSnapshot(
                membership.AccountId,
                $"traveler-{index + 1}",
                membership.CapVnd!.Value,
                Array.AsReadOnly(interests),
                Array.AsReadOnly(visited)));
        }

        return Result.Success(new Graph1CreationContext(
            group.GroupId,
            group.TotalBudgetVnd!.Value,
            members.AsReadOnly()));
    }
}
