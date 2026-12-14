using System.Globalization;
using System.Text;
using System.Text.Json;
using Domain.Shared;

namespace AITravelPlanner.Application.Graph1;

public sealed record Graph1ProposalTraveler(string Alias, bool HasInterests);

public static class Graph1ProposalValidator
{
    private static readonly Error InvalidProposal = new(
        "https://ai-travel.example/problems/invalid-candidate-proposal",
        "The candidate proposal is invalid.",
        "invalid-candidate-proposal");

    public static Result Validate(
        JsonElement proposal,
        IReadOnlyCollection<string> candidatePool,
        IReadOnlyCollection<Graph1ProposalTraveler> travelers,
        IReadOnlyCollection<DateOnly> dates)
    {
        if (!HasExactlyProperties(proposal, ["candidates", "dayFramework"])
            || !proposal.TryGetProperty("candidates", out var candidates)
            || candidates.ValueKind != JsonValueKind.Array
            || candidates.GetArrayLength() is < 8 or > 12
            || !proposal.TryGetProperty("dayFramework", out var framework)
            || framework.ValueKind != JsonValueKind.Array)
        {
            return Result.Failure(InvalidProposal);
        }

        var pool = candidatePool.ToHashSet(StringComparer.Ordinal);
        var travelerMap = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var traveler in travelers)
        {
            if (string.IsNullOrWhiteSpace(traveler.Alias)
                || !travelerMap.TryAdd(traveler.Alias, traveler.HasInterests))
            {
                return Result.Failure(InvalidProposal);
            }
        }
        if (travelerMap.Count == 0)
            return Result.Failure(InvalidProposal);

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var candidate in candidates.EnumerateArray())
        {
            if (!HasExactlyProperties(candidate, ["placeId", "scores"])
                || !TryReadString(candidate, "placeId", out var id)
                || !pool.Contains(id) || !ids.Add(id)
                || !candidate.TryGetProperty("scores", out var scores)
                || scores.ValueKind != JsonValueKind.Array
                || scores.GetArrayLength() != travelerMap.Count)
            {
                return Result.Failure(InvalidProposal);
            }

            var scored = new HashSet<string>(StringComparer.Ordinal);
            foreach (var score in scores.EnumerateArray())
            {
                if (!HasExactlyProperties(score, ["travelerAlias", "score", "reason"])
                    || !TryReadString(score, "travelerAlias", out var alias)
                    || !travelerMap.TryGetValue(alias, out var hasInterests)
                    || !scored.Add(alias)
                    || !score.TryGetProperty("score", out var value)
                    || value.ValueKind != JsonValueKind.Number
                    || !value.TryGetInt32(out var number) || number is < 0 or > 10
                    || (!hasInterests && number != 5)
                    || !TryReadString(score, "reason", out var reason)
                    || reason.Trim().EnumerateRunes().Count() is < 1 or > 300)
                {
                    return Result.Failure(InvalidProposal);
                }
            }
        }

        var expectedDates = dates.ToHashSet();
        if (expectedDates.Count != dates.Count || framework.GetArrayLength() != expectedDates.Count)
            return Result.Failure(InvalidProposal);

        var seenDates = new HashSet<DateOnly>();
        var assigned = new HashSet<string>(StringComparer.Ordinal);
        foreach (var day in framework.EnumerateArray())
        {
            if (!HasExactlyProperties(day, ["date", "morning", "afternoon", "evening"])
                || !TryReadString(day, "date", out var date)
                || !DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var parsed)
                || !expectedDates.Contains(parsed) || !seenDates.Add(parsed))
            {
                return Result.Failure(InvalidProposal);
            }

            foreach (var slot in new[] { "morning", "afternoon", "evening" })
            {
                if (!day.TryGetProperty(slot, out var places) || places.ValueKind != JsonValueKind.Array)
                    return Result.Failure(InvalidProposal);
                foreach (var place in places.EnumerateArray())
                {
                    if (place.ValueKind != JsonValueKind.String
                        || place.GetString() is not { } placeId
                        || !ids.Contains(placeId) || !assigned.Add(placeId))
                    {
                        return Result.Failure(InvalidProposal);
                    }
                }
            }
        }

        return assigned.Count > 0 ? Result.Success() : Result.Failure(InvalidProposal);
    }

    private static bool HasExactlyProperties(JsonElement element, string[] expected)
    {
        if (element.ValueKind != JsonValueKind.Object)
            return false;
        var properties = element.EnumerateObject().Select(property => property.Name).ToArray();
        return properties.Length == expected.Length
            && properties.Distinct(StringComparer.Ordinal).Count() == expected.Length
            && expected.All(property => properties.Contains(property, StringComparer.Ordinal));
    }

    private static bool TryReadString(JsonElement element, string name, out string value)
    {
        value = string.Empty;
        if (!element.TryGetProperty(name, out var property)
            || property.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(property.GetString()))
        {
            return false;
        }
        value = property.GetString()!;
        return true;
    }
}
