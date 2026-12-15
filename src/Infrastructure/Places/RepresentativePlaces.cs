using AITravelPlanner.Domain.Places;

namespace AITravelPlanner.Infrastructure.Places;

/// <summary>
/// Selects a representative slice of the eligible catalog instead of a
/// source-ID prefix. Places are interleaved round-robin over category, then
/// district, then indoor/outdoor, and finally source ID, so every represented
/// category appears before any category repeats.
/// </summary>
public static class RepresentativePlaces
{
    public static IReadOnlyList<PlaceCatalogRecord> Select(
        IEnumerable<PlaceCatalogRecord> places,
        int limit)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(limit);

        var groups = places
            .GroupBy(place => GroupKey(place))
            .OrderBy(group => group.Key.Category, StringComparer.Ordinal)
            .ThenBy(group => group.Key.District, StringComparer.Ordinal)
            .ThenBy(group => group.Key.IndoorOutdoor, StringComparer.Ordinal)
            .Select(group => group
                .OrderBy(place => place.SourcePlaceId, StringComparer.Ordinal)
                .ToArray())
            .ToArray();

        var selected = new List<PlaceCatalogRecord>(Math.Min(limit, groups.Sum(group => group.Length)));
        for (var round = 0; selected.Count < limit; round++)
        {
            var added = false;
            foreach (var group in groups)
            {
                if (round >= group.Length)
                    continue;

                selected.Add(group[round]);
                added = true;
                if (selected.Count == limit)
                    break;
            }

            if (!added)
                break;
        }

        return selected;
    }

    private static (string Category, string District, string IndoorOutdoor) GroupKey(
        PlaceCatalogRecord place)
        => (place.Category ?? string.Empty, place.District ?? string.Empty, place.IndoorOutdoor ?? string.Empty);
}
