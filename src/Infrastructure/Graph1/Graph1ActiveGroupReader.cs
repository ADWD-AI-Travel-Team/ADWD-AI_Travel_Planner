using System.Data;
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
}
