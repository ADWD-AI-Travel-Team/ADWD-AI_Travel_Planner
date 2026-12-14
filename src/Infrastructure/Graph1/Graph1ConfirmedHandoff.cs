using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using AITravelPlanner.Application.Graph1;
using Application.Abstractions.Storage;
using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AITravelPlanner.Infrastructure.Graph1;

public sealed class Graph1ConfirmedHandoff(
    AppDbContext dbContext,
    IJsonAssetStore assetStore) : IPlacesConfirmedHandoff
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task HandoffAsync(Guid runId, CancellationToken cancellationToken)
    {
        var run = await dbContext.AgentRuns
            .Include(item => item.PlanningSession)
            .ThenInclude(item => item.Members)
            .SingleAsync(item => item.RunId == runId, cancellationToken);
        if (run.Status != "candidates_confirmed")
        {
            throw new InvalidOperationException("The run has not confirmed its candidate selection.");
        }

        var runKey = runId.ToString("D", CultureInfo.InvariantCulture);
        await assetStore.UploadAsync(
            $"{runKey}_group_context.json", BuildGroupContext(run), cancellationToken);
        await assetStore.UploadAsync(
            $"{runKey}_confirmed_places", BuildConfirmedPlaces(run), cancellationToken);
    }

    private static JsonElement BuildGroupContext(AgentRun run)
    {
        var session = run.PlanningSession;
        var dates = JsonSerializer.Deserialize<DateOnly[]>(session.Dates.GetRawText(), JsonOptions)
            ?? throw new InvalidOperationException("The stored run dates are invalid.");
        var members = session.Members
            .OrderBy(member => member.TravelerAlias, StringComparer.Ordinal)
            .ToArray();
        return JsonSerializer.SerializeToElement(new
        {
            runId = run.RunId.ToString("D", CultureInfo.InvariantCulture),
            tripRequest = new
            {
                dates = dates
                    .Select(date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
                    .ToArray(),
                startingPlaceId = session.StartingPlaceId
            },
            travelerAliases = members.Select(member => member.TravelerAlias).ToArray(),
            travelerInterests = members.Select(member => new
            {
                travelerAlias = member.TravelerAlias,
                interests = ReadInterests(member)
            }).ToArray(),
            memberCaps = members.ToDictionary(
                member => member.TravelerAlias,
                member => member.CapVnd
                    ?? throw new InvalidOperationException("The planning member cap is unavailable."),
                StringComparer.Ordinal),
            groupBudgetVnd = session.TotalBudgetVnd
                ?? throw new InvalidOperationException("The planning group budget is unavailable."),
            toolCalls = run.ToolCallCount,
            repairRounds = run.RepairRoundCount,
            activeExecutionMs = run.ActiveDurationMilliseconds
        }, JsonOptions);
    }

    private static string[] ReadInterests(PlanningMember member)
    {
        if (!member.ProfileSnapshot.TryGetProperty("interests", out var interests))
        {
            return [];
        }
        if (interests.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("The stored traveler profile is invalid.");
        }

        return interests.EnumerateArray()
            .Select(interest => interest.ValueKind == JsonValueKind.String
                ? interest.GetString()!
                : throw new InvalidOperationException("The stored traveler profile is invalid."))
            .ToArray();
    }

    private static JsonElement BuildConfirmedPlaces(AgentRun run)
    {
        var proposal = run.Candidates
            ?? throw new InvalidOperationException("The candidate proposal is unavailable.");
        var catalog = run.CandidateCatalogSnapshot
            ?? throw new InvalidOperationException("The catalog snapshot is unavailable.");
        var menus = run.CandidateMenuSnapshot
            ?? throw new InvalidOperationException("The menu snapshot is unavailable.");
        var confirmation = run.ConfirmedSelection
            ?? throw new InvalidOperationException("The confirmation is unavailable.");

        var catalogById = catalog.EnumerateArray()
            .ToDictionary(
                item => item.GetProperty("placeId").GetString()!,
                StringComparer.Ordinal);
        var menusById = menus.GetProperty("places").EnumerateArray()
            .ToDictionary(
                item => item.GetProperty("placeId").GetString()!,
                StringComparer.Ordinal);

        var candidates = new JsonArray();
        foreach (var candidate in proposal.GetProperty("candidates").EnumerateArray())
        {
            var placeId = candidate.GetProperty("placeId").GetString()!;
            if (!catalogById.TryGetValue(placeId, out var place)
                || !menusById.TryGetValue(placeId, out var menu))
            {
                throw new InvalidOperationException("The confirmed candidate snapshot is incomplete.");
            }

            var entry = new JsonObject
            {
                ["placeId"] = placeId,
                ["name"] = place.GetProperty("name").GetString(),
                ["category"] = place.GetProperty("category").GetString(),
                ["district"] = place.GetProperty("district").GetString(),
                ["indoorOutdoor"] = place.GetProperty("indoorOutdoor").GetString(),
                ["openingHours"] = JsonNode.Parse(place.GetProperty("openingHours").GetRawText()),
                ["items"] = new JsonArray(menu.GetProperty("items").EnumerateArray()
                    .OrderBy(item => item.GetProperty("itemId").GetString(), StringComparer.Ordinal)
                    .Select(item => (JsonNode)new JsonObject
                    {
                        ["itemId"] = item.GetProperty("itemId").GetString(),
                        ["displayName"] = item.GetProperty("name").GetString(),
                        ["unitPriceVnd"] = item.GetProperty("priceVnd").GetInt64()
                    })
                    .ToArray())
            };
            if (place.TryGetProperty("priceLevel", out var priceLevel)
                && priceLevel.ValueKind == JsonValueKind.Number)
            {
                entry["priceLevel"] = priceLevel.GetInt32();
            }

            candidates.Add(entry);
        }

        return JsonSerializer.SerializeToElement(new JsonObject
        {
            ["runId"] = run.RunId.ToString("D", CultureInfo.InvariantCulture),
            ["status"] = run.Status,
            ["candidates"] = candidates,
            ["confirmation"] = new JsonObject
            {
                ["selectedPlaceIds"] = JsonNode.Parse(
                    confirmation.GetProperty("selectedPlaceIds").GetRawText()),
                ["pinnedPlaceIds"] = JsonNode.Parse(
                    confirmation.GetProperty("pinnedPlaceIds").GetRawText())
            }
        }, JsonOptions);
    }
}
