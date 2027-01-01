using AITravelPlanner.Application.Places;
using AITravelPlanner.Domain.Places;

namespace AITravelPlanner.ContractTests;

public sealed class PlacePlanningEligibilityTests
{
    [Fact]
    public void Eligibility_requires_valid_hours_price_menu_and_setting()
    {
        var eligible = CreatePlace(new WeeklyOpeningHours(OpeningHours()));
        var ineligible = CreatePlace(
            new WeeklyOpeningHours(OpeningHours()),
            menuState: CatalogDataState.Invalid,
            planningRestricted: true);

        Assert.True(PlacePlanningEligibility.GetEligibility(eligible).Eligible);

        var result = PlacePlanningEligibility.GetEligibility(ineligible);
        Assert.False(result.Eligible);
        Assert.Contains("invalid-menu", result.Reasons);
        Assert.Contains("planning-restricted", result.Reasons);
    }

    [Fact]
    public void Search_accepts_partial_overlap_but_excludes_the_closing_instant()
    {
        var hours = OpeningHours();
        hours[DayOfWeek.Monday] = [new OpeningPeriod(8 * 60, 17 * 60)];
        var place = CreatePlace(new WeeklyOpeningHours(hours));
        var close = new DateTimeOffset(2026, 12, 7, 17, 0, 0, TimeSpan.FromHours(7));

        Assert.True(PlacePlanningEligibility.IsAvailableDuring(place, close.AddMinutes(-30), close.AddMinutes(30)));
        Assert.False(PlacePlanningEligibility.IsAvailableDuring(place, close, close.AddMinutes(30)));
        Assert.False(PlacePlanningEligibility.IsOpenAt(place, close));
    }

    [Fact]
    public void Is_open_at_handles_overnight_hours_and_excludes_the_closing_instant()
    {
        var hours = OpeningHours();
        hours[DayOfWeek.Monday] = [new OpeningPeriod(19 * 60, 26 * 60)];
        var place = CreatePlace(new WeeklyOpeningHours(hours));

        Assert.True(PlacePlanningEligibility.IsOpenAt(
            place,
            new DateTimeOffset(2026, 12, 8, 1, 0, 0, TimeSpan.FromHours(7))));
        Assert.False(PlacePlanningEligibility.IsOpenAt(
            place,
            new DateTimeOffset(2026, 12, 8, 2, 0, 0, TimeSpan.FromHours(7))));
    }

    [Fact]
    public void Is_open_at_handles_overnight_hours_at_the_latest_supported_date()
    {
        var date = DateOnly.MaxValue;
        var hours = OpeningHours();
        hours[date.DayOfWeek] = [new OpeningPeriod(19 * 60, 26 * 60)];
        var place = CreatePlace(new WeeklyOpeningHours(hours));

        Assert.True(PlacePlanningEligibility.IsOpenAt(
            place,
            new DateTimeOffset(9999, 12, 31, 23, 0, 0, TimeSpan.FromHours(7))));
    }

    private static Dictionary<DayOfWeek, IReadOnlyList<OpeningPeriod>> OpeningHours()
        => Enum.GetValues<DayOfWeek>()
            .ToDictionary(
                day => day,
                _ => (IReadOnlyList<OpeningPeriod>)[]);

    private static PlaceCatalogRecord CreatePlace(
        WeeklyOpeningHours openingHours,
        CatalogDataState menuState = CatalogDataState.Valid,
        bool planningRestricted = false)
        => new(
            "p001",
            "Museum",
            null,
            "museum",
            "Museum",
            "Quận 3",
            "Address",
            "Description",
            10.77m,
            106.69m,
            "poi",
            2,
            0,
            "indoor",
            60,
            CatalogDataState.Valid,
            openingHours,
            null,
            menuState,
            [new CatalogMenuItem("p001-m1", "Ticket", "ticket", 0)],
            [],
            ["history"],
            [],
            "published",
            true,
            false,
            planningRestricted);
}
