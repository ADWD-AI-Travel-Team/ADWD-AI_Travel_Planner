using System.Text.Json;
using AITravelPlanner.Application.Graph1;
using Domain.Shared;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AITravelPlanner.Infrastructure.Graph1;

public sealed class Graph1ProposalWriter(AppDbContext dbContext, IGraph1McpGuard guard) : IGraph1ProposalWriter
{
    private static readonly Error ProposalNotCurrent = new(
        "https://ai-travel.example/problems/proposal-not-current",
        "The candidate proposal can no longer be changed.", "proposal-not-current");

    public async Task<Result<Guid>> StoreAsync(
        Graph1McpCredentials credentials, JsonElement proposal, CancellationToken cancellationToken)
    {
        var authorization = await guard.BeginOperationAsync(credentials, cancellationToken);
        if (authorization.IsFailure)
            return Result.Failure<Guid>(authorization.Error);

        Result<Guid> result;
        try
        {
            var run = await dbContext.AgentRuns
                .Include(item => item.PlanningSession)
                .ThenInclude(item => item.Members)
                .SingleAsync(item => item.RunId == credentials.RunId, cancellationToken);
            if (run.StagedProposalVersion is not null)
            {
                result = Result.Failure<Guid>(ProposalNotCurrent);
            }
            else
            {
                var pool = JsonSerializer.Deserialize<string[]>(run.CandidatePool.GetRawText())
                    ?? throw new InvalidOperationException("The stored candidate pool is invalid.");
                var dates = JsonSerializer.Deserialize<DateOnly[]>(run.PlanningSession.Dates.GetRawText())
                    ?? throw new InvalidOperationException("The stored run dates are invalid.");
                var travelers = run.PlanningSession.Members.Select(member =>
                {
                    if (!member.ProfileSnapshot.TryGetProperty("interests", out var interests)
                        || interests.ValueKind != JsonValueKind.Array)
                    {
                        throw new InvalidOperationException("The stored traveler profile is invalid.");
                    }
                    return new Graph1ProposalTraveler(member.TravelerAlias, interests.GetArrayLength() > 0);
                }).ToArray();
                var validation = Graph1ProposalValidator.Validate(proposal, pool, travelers, dates);
                if (validation.IsFailure)
                {
                    result = Result.Failure<Guid>(validation.Error);
                }
                else
                {
                    var version = Guid.NewGuid();
                    run.Candidates = proposal.Clone();
                    run.CandidateProposalVersion = version;
                    await dbContext.SaveChangesAsync(cancellationToken);
                    result = Result.Success(version);
                }
            }
        }
        catch
        {
            await guard.CompleteOperationAsync(false, CancellationToken.None);
            throw;
        }

        var completion = await guard.CompleteOperationAsync(result.IsSuccess, cancellationToken);
        return completion.IsSuccess ? result : Result.Failure<Guid>(completion.Error);
    }
}
