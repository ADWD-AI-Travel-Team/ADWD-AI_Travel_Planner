using System.Text.Json;
using AITravelPlanner.Application.Mcp;
using AITravelPlanner.Application.Places;
using AITravelPlanner.Domain.Places;
using Domain.Entities;
using Domain.Shared;

namespace AITravelPlanner.Infrastructure.Mcp;

internal static class CandidateMenu
{
    public static Result<string[]> ReadPlaceIds(AgentRun run)
    {
        if (run.Candidates is not { ValueKind: JsonValueKind.Object } proposal
            || proposal.EnumerateObject().Count(property => property.NameEquals("candidates")) != 1
            || !proposal.TryGetProperty("candidates", out var candidates)
            || candidates.ValueKind != JsonValueKind.Array
            || candidates.GetArrayLength() is < 8 or > 12
            || run.CandidatePool.ValueKind != JsonValueKind.Array
            || run.CandidatePool.GetArrayLength() > 50)
        {
            return ProposalNotReady();
        }

        var pool = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in run.CandidatePool.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(item.GetString())
                || !pool.Add(item.GetString()!))
            {
                return ProposalNotReady();
            }
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var candidate in candidates.EnumerateArray())
        {
            if (candidate.ValueKind != JsonValueKind.Object
                || candidate.EnumerateObject().Count(property => property.NameEquals("placeId")) != 1
                || !candidate.TryGetProperty("placeId", out var id)
                || id.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(id.GetString())
                || !pool.Contains(id.GetString()!)
                || !ids.Add(id.GetString()!))
            {
                return ProposalNotReady();
            }
        }

        return Result.Success(ids.OrderBy(id => id, StringComparer.Ordinal).ToArray());
    }

    public static Result<McpMenuResult> Build(
        IReadOnlyList<string> placeIds,
        IReadOnlyList<PlaceCatalogRecord> publicPlaces)
    {
        var placesById = publicPlaces.ToDictionary(place => place.SourcePlaceId, StringComparer.Ordinal);
        var menus = new List<McpPlaceMenu>(placeIds.Count);
        foreach (var placeId in placeIds)
        {
            if (!placesById.TryGetValue(placeId, out var record)
                || !PlacePlanningEligibility.GetEligibility(record).Eligible)
            {
                return Result.Failure<McpMenuResult>(new Error(
                    "https://ai-travel.example/problems/tool-data-not-found",
                    "A proposed place is no longer available for planning.",
                    "tool-data-not-found"));
            }

            menus.Add(new McpPlaceMenu(
                record.SourcePlaceId,
                record.MenuItems
                    .OrderBy(item => item.SourceItemId, StringComparer.Ordinal)
                    .Select(item => new McpMenuItem(item.SourceItemId, item.Name, item.Kind, item.PriceVnd))
                    .ToArray()));
        }

        return Result.Success(new McpMenuResult(menus));
    }

    private static Result<string[]> ProposalNotReady()
        => Result.Failure<string[]>(new Error(
            "https://ai-travel.example/problems/candidate-proposal-not-ready",
            "The run does not have a valid candidate proposal.",
            "candidate-proposal-not-ready"));
}
