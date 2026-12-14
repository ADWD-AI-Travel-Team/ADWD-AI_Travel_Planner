using AITravelPlanner.Application.Graph1;
using Domain.Entities;
using Domain.Shared;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AITravelPlanner.Infrastructure.Graph1;

public sealed class Graph1RepairReservations(AppDbContext dbContext, IGraph1McpGuard guard)
    : IGraph1RepairReservations
{
    private static readonly Error LimitReached = new(
        "https://ai-travel.example/problems/repair-limit-reached",
        "No repair rounds remain.", "repair-limit-reached");

    public async Task<Result<int>> ReserveAsync(
        Graph1McpCredentials credentials, Guid attemptId, CancellationToken cancellationToken)
    {
        var authorization = await guard.BeginOperationAsync(credentials, cancellationToken);
        if (authorization.IsFailure)
            return Result.Failure<int>(authorization.Error);
        Result<int> result;
        try
        {
            var existing = await dbContext.Graph1RepairAttempts.AsNoTracking().SingleOrDefaultAsync(
                item => item.RunId == credentials.RunId && item.AttemptId == attemptId, cancellationToken);
            if (existing is not null)
            {
                result = Result.Success(existing.Round);
            }
            else
            {
                var run = await dbContext.AgentRuns.SingleAsync(item => item.RunId == credentials.RunId, cancellationToken);
                if (run.RepairRoundCount >= 2)
                    result = Result.Failure<int>(LimitReached);
                else
                {
                    run.RepairRoundCount++;
                    dbContext.Graph1RepairAttempts.Add(new Graph1RepairAttempt
                    {
                        RunId = credentials.RunId,
                        AttemptId = attemptId,
                        Round = run.RepairRoundCount
                    });
                    await dbContext.SaveChangesAsync(cancellationToken);
                    result = Result.Success(run.RepairRoundCount);
                }
            }
        }
        catch
        {
            await guard.CompleteOperationAsync(false, CancellationToken.None);
            throw;
        }
        var completion = await guard.CompleteOperationAsync(result.IsSuccess, cancellationToken);
        return completion.IsSuccess ? result : Result.Failure<int>(completion.Error);
    }
}
