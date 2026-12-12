using AITravelPlanner.Domain.Places;

namespace AITravelPlanner.Application.Places;

public static class PlacePlanningEligibility
{
    public static bool IsPublic(PlaceCatalogRecord record)
        => record.IsHcmc
            && !record.IsDeleted
            && string.Equals(record.PublicationState, "published", StringComparison.Ordinal);

    public static bool HasValidPublicData(PlaceCatalogRecord record)
        => !string.IsNullOrEmpty(record.SourcePlaceId)
            && !string.IsNullOrWhiteSpace(record.Name)
            && !string.IsNullOrWhiteSpace(record.Category)
            && !string.IsNullOrWhiteSpace(record.CategoryLabel)
            && !string.IsNullOrWhiteSpace(record.District)
            && !string.IsNullOrWhiteSpace(record.Address)
            && !string.IsNullOrWhiteSpace(record.Description)
            && record.Latitude is >= -90 and <= 90
            && record.Longitude is >= -180 and <= 180
            && record.CoordinatePrecision is "poi" or "street";

    public static PlanningEligibilityResponse GetEligibility(PlaceCatalogRecord record)
    {
        var reasons = new List<string>();
        if (record.OpeningHoursState == CatalogDataState.Missing)
        {
            reasons.Add("missing-opening-hours");
        }
        else if (record.OpeningHoursState == CatalogDataState.Invalid
            || record.OpeningHours is null
            || !IsValidOpeningHours(record.OpeningHours))
        {
            reasons.Add("invalid-opening-hours");
        }

        if (record.TicketPriceVnd is null)
        {
            reasons.Add("missing-ticket-price");
        }
        else if (record.TicketPriceVnd < 0)
        {
            reasons.Add("invalid-ticket-price");
        }

        if (record.IndoorOutdoor is not ("indoor" or "outdoor"))
        {
            reasons.Add("missing-required-data");
        }

        var menuState = GetMenuState(record);
        if (menuState == CatalogDataState.Missing)
        {
            reasons.Add("missing-menu");
        }
        else if (menuState == CatalogDataState.Invalid)
        {
            reasons.Add("invalid-menu");
        }

        if (record.PlanningRestricted)
        {
            reasons.Add("planning-restricted");
        }

        return new PlanningEligibilityResponse(reasons.Count == 0, reasons);
    }

    public static CatalogDataState GetMenuState(PlaceCatalogRecord record)
    {
        if (record.MenuState != CatalogDataState.Valid || record.MenuItems.Count == 0)
        {
            return record.MenuState == CatalogDataState.Invalid
                ? CatalogDataState.Invalid
                : CatalogDataState.Missing;
        }

        var itemIds = new HashSet<string>(StringComparer.Ordinal);
        return record.MenuItems.All(item =>
            !string.IsNullOrWhiteSpace(item.SourceItemId)
            && itemIds.Add(item.SourceItemId)
            && !string.IsNullOrWhiteSpace(item.Name)
            && item.Kind is "ticket" or "food" or "drink" or "service"
            && item.PriceVnd >= 0)
            ? CatalogDataState.Valid
            : CatalogDataState.Invalid;
    }

    public static bool IsValidOpeningHours(WeeklyOpeningHours hours)
    {
        if (hours.Days.Count != 7
            || Enum.GetValues<DayOfWeek>().Any(day => !hours.Days.ContainsKey(day)))
        {
            return false;
        }

        return hours.Days.Values.All(periods =>
        {
            var ordered = periods.OrderBy(period => period.OpensAtMinutes).ToArray();
            for (var index = 0; index < ordered.Length; index++)
            {
                var period = ordered[index];
                if (period.OpensAtMinutes is < 0 or > 1439
                    || period.ClosesAtMinutes <= period.OpensAtMinutes
                    || period.ClosesAtMinutes > 1560
                    || (index > 0 && ordered[index - 1].ClosesAtMinutes > period.OpensAtMinutes))
                {
                    return false;
                }
            }

            return true;
        });
    }

    public static bool IsAvailableDuring(
        PlaceCatalogRecord record,
        DateTimeOffset visitStart,
        DateTimeOffset visitEnd)
    {
        if (record.OpeningHoursState != CatalogDataState.Valid
            || record.OpeningHours is null
            || !IsValidOpeningHours(record.OpeningHours)
            || visitEnd <= visitStart)
        {
            return false;
        }

        if (visitEnd - visitStart >= TimeSpan.FromDays(7))
        {
            return record.OpeningHours.Days.Values.Any(periods => periods.Count > 0);
        }

        var firstDate = DateOnly.FromDateTime(visitStart.DateTime).AddDays(-1);
        var lastDate = DateOnly.FromDateTime(visitEnd.DateTime);
        for (var date = firstDate; date <= lastDate; date = date.AddDays(1))
        {
            var day = date.ToDateTime(TimeOnly.MinValue);
            foreach (var period in record.OpeningHours.Days[date.DayOfWeek])
            {
                var opensAt = new DateTimeOffset(day.AddMinutes(period.OpensAtMinutes), visitStart.Offset);
                var closesAt = new DateTimeOffset(day.AddMinutes(period.ClosesAtMinutes), visitStart.Offset);
                if (opensAt < visitEnd && closesAt > visitStart)
                {
                    return true;
                }
            }
        }

        return false;
    }

    public static bool IsOpenAt(PlaceCatalogRecord record, DateTimeOffset instant)
    {
        if (record.OpeningHoursState != CatalogDataState.Valid
            || record.OpeningHours is null
            || !IsValidOpeningHours(record.OpeningHours))
        {
            return false;
        }

        var localDate = DateOnly.FromDateTime(instant.DateTime);
        for (var dayOffset = -1; dayOffset <= 0; dayOffset++)
        {
            if (dayOffset < 0 && localDate == DateOnly.MinValue)
                continue;

            var date = localDate.AddDays(dayOffset);
            var dayStart = date.ToDateTime(TimeOnly.MinValue);
            foreach (var period in record.OpeningHours.Days[date.DayOfWeek])
            {
                var opensAt = new DateTimeOffset(
                    dayStart.AddMinutes(period.OpensAtMinutes),
                    instant.Offset);
                DateTimeOffset closesAt;
                try
                {
                    closesAt = new DateTimeOffset(
                        dayStart.AddMinutes(period.ClosesAtMinutes),
                        instant.Offset);
                }
                catch (ArgumentOutOfRangeException)
                {
                    closesAt = DateTimeOffset.MaxValue;
                }

                if (opensAt <= instant && closesAt > instant)
                    return true;
            }
        }

        return false;
    }
}
