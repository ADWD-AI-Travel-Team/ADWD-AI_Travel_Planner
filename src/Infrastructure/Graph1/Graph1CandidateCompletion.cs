using AITravelPlanner.Application.Graph1;
using AITravelPlanner.Application.Places;
using AITravelPlanner.Infrastructure.Mcp;
using Domain.Shared;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AITravelPlanner.Infrastructure.Graph1;

public sealed class Graph1CandidateCompletion(
    AppDbContext dbContext,
    IPlaceCatalog catalog,
    IGraph1McpGuard guard) : IGraph1CandidateCompletion
{
    private static readonly Error ProposalNotCurrent = new(
        "https://ai-travel.example/problems/proposal-not-current",
        "The candidate proposal or staged data is not current.", "proposal-not-current");
    private static readonly Error CatalogChanged = new(
        "https://ai-travel.example/problems/candidate-catalog-changed",
        "The candidate catalog changed after staging.", "candidate-catalog-changed");

    public async Task<Result> CompleteAsync(
        Graph1McpCredentials credentials, Guid proposalVersion, CancellationToken cancellationToken)
    {
        var authorization = await guard.BeginOperationAsync(
            credentials, cancellationToken, lockCatalog: true, allowReady: true);
        if (authorization.IsFailure)
            return authorization;

        Result result;
        var commit = false;
        try
        {
            var run = await dbContext.AgentRuns.SingleAsync(item => item.RunId == credentials.RunId, cancellationToken);
            if (run.Status == "awaiting_candidate_confirmation"
                && run.CandidateProposalVersion == proposalVersion
                && run.CandidateCatalogSnapshot is not null && run.CandidateMenuSnapshot is not null)
            {
                result = Result.Success();
            }
            else if (run.CandidateProposalVersion != proposalVersion || run.StagedProposalVersion != proposalVersion
                || run.StagedMenuSnapshot is null || run.StagedCatalogSnapshot is null
                || string.IsNullOrEmpty(run.StagedCatalogFingerprint))
            {
                result = Result.Failure(ProposalNotCurrent);
            }
            else
            {
                var ids = CandidateMenu.ReadPlaceIds(run);
                if (ids.IsFailure)
                {
                    result = Result.Failure(ProposalNotCurrent);
                }
                else
                {
                    var expected = ids.Value.ToHashSet(StringComparer.Ordinal);
                    var places = (await catalog.ReadAsync(cancellationToken))
                        .Where(place => expected.Contains(place.SourcePlaceId) && PlacePlanningEligibility.IsPublic(place))
                        .ToArray();
                    if (places.Length != expected.Count
                        || places.Select(place => place.SourcePlaceId).Distinct(StringComparer.Ordinal).Count() != expected.Count
                        || places.Any(place => !PlacePlanningEligibility.HasValidPublicData(place)
                            || !PlacePlanningEligibility.GetEligibility(place).Eligible)
                        || Graph1CandidateSnapshot.Fingerprint(places) != run.StagedCatalogFingerprint)
                    {
                        run.Status = "failed";
                        run.FailureCode = "candidate-catalog-changed";
                        result = Result.Failure(CatalogChanged);
                    }
                    else
                    {
                        run.CandidateMenuSnapshot = run.StagedMenuSnapshot;
                        run.CandidateCatalogSnapshot = run.StagedCatalogSnapshot;
                        run.Status = "awaiting_candidate_confirmation";
                        result = Result.Success();
                    }
                    await dbContext.SaveChangesAsync(cancellationToken);
                    commit = true;
                }
            }
        }
        catch
        {
            await guard.CompleteOperationAsync(false, CancellationToken.None);
            throw;
        }

        var completion = await guard.CompleteOperationAsync(commit, cancellationToken);
        return completion.IsSuccess ? result : completion;
    }
}
