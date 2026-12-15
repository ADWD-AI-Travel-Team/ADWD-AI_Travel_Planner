using System.Globalization;
using AITravelPlanner.Domain.Places;

namespace AITravelPlanner.Application.Schedules;

/// <summary>The trusted data one Save validation may use, read once.</summary>
public sealed record ValidationContext(
    IReadOnlyDictionary<string, PlaceCatalogRecord> CatalogByPlace,
    IReadOnlyDictionary<string, (PlaceCatalogRecord Place, CatalogMenuItem Item)> CatalogByItem,
    IReadOnlyDictionary<string, int> TravelIndexes,
    int?[][] TravelMinutes,
    IReadOnlyDictionary<string, IReadOnlyList<int>> Weather,
    IReadOnlyDictionary<string, long> CapsByAlias,
    long GroupTotal);

/// <summary>Pure V1-V5 validation of a final schedule. It makes no model or network calls.</summary>
public static class ScheduleValidator
{
    public const int RainAbovePercent = 60;

    public static IReadOnlyList<SaveViolation> Validate(
        ValidationContext context,
        SaveRequest request,
        out IReadOnlyDictionary<string, long> memberTotals)
    {
        var violations = new List<SaveViolation>();
        var totals = context.CapsByAlias.Keys.ToDictionary(alias => alias, _ => 0L, StringComparer.Ordinal);

        ValidatePlaces(context, request, violations);
        ValidateHours(request, context, violations);
        ValidateTravel(request, context, violations);
        ValidateCost(context, request, violations, totals);
        ValidateRain(request, context, violations);

        memberTotals = totals;
        var order = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["V1"] = 1,
            ["V2"] = 2,
            ["V3"] = 3,
            ["V4"] = 4,
            ["V5"] = 5
        };
        return violations
            .OrderBy(violation => order[violation.Rule])
            .ToArray();
    }

    private static void ValidatePlaces(
        ValidationContext context, SaveRequest request, List<SaveViolation> violations)
    {
        foreach (var stop in request.Days.SelectMany(day => day.Stops))
        {
            if (!context.CatalogByPlace.TryGetValue(stop.PlaceId, out var place)
                || place.PublicationState != "published"
                || place.IsDeleted
                || place.PlanningRestricted)
            {
                violations.Add(new SaveViolation(
                    "V1", "unknown-place", $"Place '{stop.PlaceId}' does not exist or is unavailable."));
                continue;
            }

            foreach (var item in stop.Items)
            {
                if (item.Quantity is < 1 or > 99)
                {
                    violations.Add(new SaveViolation(
                        "V1", "unknown-item", "A selected item quantity is invalid."));
                }

                if (!context.CatalogByItem.TryGetValue(item.ItemId, out var entry))
                {
                    violations.Add(new SaveViolation(
                        "V1", "unknown-item", $"Item '{item.ItemId}' does not exist."));
                }
                else if (!string.Equals(entry.Place.SourcePlaceId, stop.PlaceId, StringComparison.Ordinal))
                {
                    violations.Add(new SaveViolation(
                        "V1",
                        "item-place-mismatch",
                        $"Item '{item.ItemId}' does not belong to place '{stop.PlaceId}'."));
                }
            }
        }
    }

    private static void ValidateHours(
        SaveRequest request, ValidationContext context, List<SaveViolation> violations)
    {
        foreach (var day in request.Days)
        {
            foreach (var stop in day.Stops)
            {
                if (!context.CatalogByPlace.TryGetValue(stop.PlaceId, out var place))
                    continue;
                if (place.OpeningHoursState != CatalogDataState.Valid || place.OpeningHours is null)
                {
                    violations.Add(new SaveViolation(
                        "V2",
                        "opening-hours-unavailable",
                        $"Opening hours are unavailable for place '{stop.PlaceId}'.",
                        stop.PlaceId));
                    continue;
                }

                if (!TryParseTime(stop.StartTime, out var start)
                    || !TryParseTime(stop.EndTime, out var end)
                    || end <= start)
                {
                    violations.Add(new SaveViolation(
                        "V2",
                        "outside-opening-hours",
                        $"The stop at place '{stop.PlaceId}' has invalid times.",
                        stop.PlaceId));
                    continue;
                }

                if (!IsCovered(place.OpeningHours, day.Date, start, end))
                {
                    violations.Add(new SaveViolation(
                        "V2",
                        "outside-opening-hours",
                        $"The stop at place '{stop.PlaceId}' is outside opening hours.",
                        stop.PlaceId));
                }
            }
        }
    }

    private static void ValidateTravel(
        SaveRequest request, ValidationContext context, List<SaveViolation> violations)
    {
        foreach (var day in request.Days)
        {
            for (var index = 1; index < day.Stops.Count; index++)
            {
                var previous = day.Stops[index - 1];
                var stop = day.Stops[index];
                if (!TryParseTime(previous.EndTime, out var previousEnd)
                    || !TryParseTime(stop.StartTime, out var start))
                {
                    continue;
                }

                var available = (start - previousEnd).TotalMinutes;
                if (!context.TravelIndexes.TryGetValue(previous.PlaceId, out var from)
                    || !context.TravelIndexes.TryGetValue(stop.PlaceId, out var to)
                    || context.TravelMinutes[from][to] is not { } minutes)
                {
                    violations.Add(new SaveViolation(
                        "V3",
                        "travel-time-unavailable",
                        $"No travel time is available from '{previous.PlaceId}' to '{stop.PlaceId}'."));
                    continue;
                }

                if (available < minutes)
                {
                    violations.Add(new SaveViolation(
                        "V3",
                        "travel-gap-too-short",
                        $"{minutes} min are needed from '{previous.PlaceId}' to "
                        + $"'{stop.PlaceId}', but the gap is {available} min."));
                }
            }
        }
    }

    private static void ValidateCost(
        ValidationContext context,
        SaveRequest request,
        List<SaveViolation> violations,
        Dictionary<string, long> totals)
    {
        foreach (var stop in request.Days.SelectMany(day => day.Stops))
        {
            foreach (var item in stop.Items)
            {
                if (!context.CatalogByItem.TryGetValue(item.ItemId, out var entry)
                    || !string.Equals(entry.Place.SourcePlaceId, stop.PlaceId, StringComparison.Ordinal))
                {
                    continue;
                }

                if (!totals.TryGetValue(item.TravelerAlias, out var current))
                {
                    violations.Add(new SaveViolation(
                        "V4", "cost-unavailable", $"Unknown traveler '{item.TravelerAlias}'."));
                    continue;
                }

                try
                {
                    totals[item.TravelerAlias] = checked(current + entry.Item.PriceVnd * item.Quantity);
                }
                catch (OverflowException)
                {
                    violations.Add(new SaveViolation(
                        "V4",
                        "cost-unavailable",
                        "The authoritative item prices exceed the supported cost range."));
                }
            }
        }

        if (context.CapsByAlias.Count == 0)
        {
            violations.Add(new SaveViolation(
                "V4", "budget-not-configured", "A required budget is not configured."));
            return;
        }

        var lowestCap = context.CapsByAlias.Values.Min();
        foreach (var (alias, total) in totals)
        {
            if (total > context.CapsByAlias[alias])
            {
                violations.Add(new SaveViolation(
                    "V4", "member-budget-exceeded",
                    $"The schedule exceeds traveler '{alias}' budget."));
            }

            if (total > lowestCap)
            {
                violations.Add(new SaveViolation(
                    "V4", "lowest-group-cap-exceeded",
                    $"The schedule exceeds the lowest planning-member cap for traveler '{alias}'."));
            }
        }

        var groupTotal = totals.Values.Sum();
        if (groupTotal > context.GroupTotal)
        {
            violations.Add(new SaveViolation(
                "V4", "group-total-exceeded", "The schedule exceeds the planning-session total."));
        }
    }

    private static void ValidateRain(
        SaveRequest request, ValidationContext context, List<SaveViolation> violations)
    {
        foreach (var day in request.Days)
        {
            foreach (var stop in day.Stops)
            {
                if (!context.CatalogByPlace.TryGetValue(stop.PlaceId, out var place)
                    || place.IndoorOutdoor != "outdoor"
                    || !TryParseTime(stop.StartTime, out var start)
                    || !TryParseTime(stop.EndTime, out var end))
                {
                    continue;
                }

                if (!context.Weather.TryGetValue(day.Date, out var rain) || rain.Count != 24)
                {
                    violations.Add(new SaveViolation(
                        "V5",
                        "weather-unavailable",
                        $"Weather coverage is unavailable for place '{stop.PlaceId}'.",
                        stop.PlaceId));
                    continue;
                }

                var firstHour = start.Hour;
                var lastHour = end.Minute == 0 ? end.Hour - 1 : end.Hour;
                for (var hour = firstHour; hour <= lastHour && hour is >= 0 and < 24; hour++)
                {
                    if (rain[hour] > RainAbovePercent)
                    {
                        violations.Add(new SaveViolation(
                            "V5",
                            "rain-risk-too-high",
                            $"Outdoor stop '{stop.PlaceId}' has rain risk above "
                            + $"{RainAbovePercent} percent.",
                            stop.PlaceId));
                        break;
                    }
                }
            }
        }
    }

    private static bool TryParseTime(string value, out TimeOnly time)
        => TimeOnly.TryParseExact(
            value,
            "HH:mm",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out time);

    /// <summary>
    /// The whole half-open interval must sit inside continuous opening coverage for
    /// that local weekday, including the carry-over of the previous day.
    /// </summary>
    public static bool IsCovered(
        WeeklyOpeningHours hours, string date, TimeOnly start, TimeOnly end)
    {
        if (!DateOnly.TryParseExact(
                date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            return false;
        }

        var startMinutes = start.Hour * 60 + start.Minute;
        var endMinutes = end.Hour * 60 + end.Minute;
        var segments = new List<(long Start, long End)>();
        for (var offset = -1; offset <= 0; offset++)
        {
            var current = day.AddDays(offset);
            if (!hours.Days.TryGetValue(current.DayOfWeek, out var periods))
                continue;
            var dayStart = (long)offset * 24 * 60;
            foreach (var period in periods)
            {
                segments.Add((dayStart + period.OpensAtMinutes, dayStart + period.ClosesAtMinutes));
            }
        }

        var coveredUntil = (long)startMinutes;
        foreach (var segment in segments.OrderBy(segment => segment.Start))
        {
            if (segment.End <= coveredUntil)
                continue;
            if (segment.Start > coveredUntil)
                return false;
            coveredUntil = segment.End;
            if (coveredUntil >= endMinutes)
                return true;
        }

        return coveredUntil >= endMinutes;
    }
}
