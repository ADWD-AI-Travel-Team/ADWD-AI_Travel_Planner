using AITravelPlanner.Application.Schedules;
using AITravelPlanner.Domain.Places;

namespace AITravelPlanner.ContractTests;

public sealed class ScheduleValidatorTests
{
    private static readonly string[] Days = ["mon", "tue", "wed", "thu", "fri", "sat", "sun"];

    private static PlaceCatalogRecord Place(
        string id,
        string setting = "indoor",
        IReadOnlyList<CatalogMenuItem>? menu = null,
        WeeklyOpeningHours? hours = null)
        => new(
            id,
            $"Place {id}",
            null,
            "museum",
            "Museum",
            "District 1",
            "Address",
            "Description",
            10.77m,
            106.69m,
            "poi",
            1,
            0,
            setting,
            60,
            CatalogDataState.Valid,
            hours ?? new WeeklyOpeningHours(Days.ToDictionary(
                day => DayOfWeekFor(day), _ => (IReadOnlyList<OpeningPeriod>)[new OpeningPeriod(8 * 60, 11 * 60), new OpeningPeriod(13 * 60, 17 * 60)])),
            null,
            CatalogDataState.Valid,
            menu ?? [new CatalogMenuItem($"{id}-m1", "Entry", "ticket", 50_000)],
            [],
            [],
            [],
            "published",
            true,
            false,
            false);

    private static DayOfWeek DayOfWeekFor(string day) => day switch
    {
        "mon" => DayOfWeek.Monday,
        "tue" => DayOfWeek.Tuesday,
        "wed" => DayOfWeek.Wednesday,
        "thu" => DayOfWeek.Thursday,
        "fri" => DayOfWeek.Friday,
        "sat" => DayOfWeek.Saturday,
        _ => DayOfWeek.Sunday
    };

    private static ValidationContext Context(
        IReadOnlyList<PlaceCatalogRecord> places,
        int[]? rain = null,
        IReadOnlyDictionary<string, long>? caps = null,
        long groupTotal = 1_000_000)
    {
        var catalog = places.ToDictionary(place => place.SourcePlaceId, StringComparer.Ordinal);
        var travelIndexes = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var index = 0; index < places.Count; index++)
            travelIndexes[places[index].SourcePlaceId] = index;
        var matrix = places
            .Select((from, row) => places.Select((to, column) => (int?)(row == column ? 0 : 10)).ToArray())
            .ToArray();
        return new ValidationContext(
            catalog,
            places.SelectMany(place => place.MenuItems.Select(item => (Place: place, Item: item)))
                .ToDictionary(entry => entry.Item.SourceItemId, StringComparer.Ordinal),
            travelIndexes,
            matrix,
            new Dictionary<string, IReadOnlyList<int>>(StringComparer.Ordinal)
            {
                ["2026-12-14"] = rain ?? Enumerable.Repeat(0, 24).ToArray()
            },
            caps ?? new Dictionary<string, long>(StringComparer.Ordinal) { ["m1"] = 500_000, ["m2"] = 1_000_000 },
            groupTotal);
    }

    private static SaveRequest Request(params SaveDay[] days)
        => new(1, days, []);

    private static SaveDay Day(params SaveStop[] stops)
        => new("2026-12-14", stops);

    private static SaveStop Stop(string place, string start, string end, params SaveItem[] items)
        => new(place, start, end, items);

    private static SaveItem Item(string id, string alias = "m1", int quantity = 1)
        => new(id, alias, quantity);

    [Fact]
    public void Valid_schedule_passes_and_totals_are_computed()
    {
        var context = Context([Place("p1"), Place("p2")]);
        var request = Request(Day(
            Stop("p1", "08:30", "09:30", Item("p1-m1")),
            Stop("p2", "09:45", "10:45", Item("p2-m1"))));

        var violations = ScheduleValidator.Validate(context, request, out var totals);

        Assert.Empty(violations);
        Assert.Equal(100_000, totals["m1"]);
    }

    [Fact]
    public void Unknown_place_and_foreign_item_are_v1()
    {
        var context = Context([Place("p1"), Place("p2")]);
        var request = Request(Day(
            Stop("p9", "08:30", "09:30", Item("p1-m1")),
            Stop("p1", "09:45", "10:45", Item("p2-m1"))));

        var violations = ScheduleValidator.Validate(context, request, out _);

        Assert.Equal(["V1", "V1"], violations
            .Where(violation => violation.Rule == "V1")
            .Select(violation => violation.Rule));
        Assert.Contains(violations, violation => violation.Code == "unknown-place");
        Assert.Contains(violations, violation => violation.Code == "item-place-mismatch");
    }

    [Fact]
    public void Midday_break_is_not_bridged()
    {
        var context = Context([Place("p1")]);
        var request = Request(Day(Stop("p1", "10:30", "13:30", Item("p1-m1"))));

        var violations = ScheduleValidator.Validate(context, request, out _);

        Assert.Equal("V2", Assert.Single(violations).Rule);
    }

    [Fact]
    public void Saturday_2600_does_not_cover_Monday_morning_but_carries_into_sunday()
    {
        var lateHours = new WeeklyOpeningHours(new Dictionary<DayOfWeek, IReadOnlyList<OpeningPeriod>>
        {
            [DayOfWeek.Monday] = [],
            [DayOfWeek.Tuesday] = [],
            [DayOfWeek.Wednesday] = [],
            [DayOfWeek.Thursday] = [],
            [DayOfWeek.Friday] = [],
            [DayOfWeek.Saturday] = [new OpeningPeriod(17 * 60, 26 * 60)],
            [DayOfWeek.Sunday] = []
        });
        var context = Context([Place("p1", hours: lateHours)]);

        var inside = Request(new SaveDay("2026-12-20", [Stop("p1", "01:00", "01:30", Item("p1-m1"))]));
        Assert.Empty(ScheduleValidator.Validate(context, inside, out _));

        var outside = Request(new SaveDay("2026-12-21", [Stop("p1", "01:00", "01:30", Item("p1-m1"))]));
        Assert.Equal("V2", Assert.Single(ScheduleValidator.Validate(context, outside, out _)).Rule);
    }

    [Fact]
    public void Travel_gap_shorter_than_the_matrix_is_v3()
    {
        var context = Context([Place("p1"), Place("p2")]);
        var request = Request(Day(
            Stop("p1", "08:30", "09:30", Item("p1-m1")),
            Stop("p2", "09:35", "10:35", Item("p2-m1"))));

        var violations = ScheduleValidator.Validate(context, request, out _);

        Assert.Equal("V3", Assert.Single(violations).Rule);
    }

    [Fact]
    public void Member_over_lowest_cap_and_group_total_are_v4()
    {
        var context = Context(
            [Place("p1")],
            caps: new Dictionary<string, long>(StringComparer.Ordinal)
            {
                ["m1"] = 1_000_000,
                ["m2"] = 30_000
            },
            groupTotal: 40_000);
        var request = Request(Day(Stop("p1", "08:30", "09:30", Item("p1-m1"))));

        var violations = ScheduleValidator.Validate(context, request, out _);

        Assert.Equal(["V4", "V4"], violations.Select(violation => violation.Rule));
        Assert.Contains(violations, violation => violation.Code == "lowest-group-cap-exceeded");
        Assert.Contains(violations, violation => violation.Code == "group-total-exceeded");
    }

    [Fact]
    public void Rain_passes_at_60_and_fails_above_60_or_when_missing()
    {
        var context = Context([Place("p1", setting: "outdoor")], rain: Enumerable.Repeat(60, 24).ToArray());
        var request = Request(Day(Stop("p1", "09:00", "10:00", Item("p1-m1"))));
        Assert.Empty(ScheduleValidator.Validate(context, request, out _));

        var rainy = Enumerable.Repeat(0, 24).ToArray();
        rainy[9] = 61;
        var context61 = Context([Place("p1", setting: "outdoor")], rain: rainy);
        Assert.Equal("V5", Assert.Single(ScheduleValidator.Validate(context61, request, out _)).Rule);

        var requestLate = Request(Day(Stop("p1", "23:00", "23:59", Item("p1-m1"))));
        var lateHours = new WeeklyOpeningHours(new Dictionary<DayOfWeek, IReadOnlyList<OpeningPeriod>>
        {
            [DayOfWeek.Monday] = [new OpeningPeriod(0, 24 * 60)]
        });
        var openAllDay = Context([Place("p1", setting: "outdoor", hours: lateHours)],
            rain: Enumerable.Repeat(0, 12).ToArray());
        Assert.Equal("V5", Assert.Single(ScheduleValidator.Validate(openAllDay, requestLate, out _)).Rule);
    }

    [Fact]
    public void Indoor_stop_is_not_refused_for_rain()
    {
        var rainy = Enumerable.Repeat(0, 24).ToArray();
        rainy[9] = 90;
        var context = Context([Place("p1")], rain: rainy);
        var request = Request(Day(Stop("p1", "08:30", "09:30", Item("p1-m1"))));

        Assert.Empty(ScheduleValidator.Validate(context, request, out _));
    }

    [Fact]
    public void All_violations_are_reported_in_rule_order()
    {
        var rainy = Enumerable.Repeat(0, 24).ToArray();
        rainy[9] = 90;
        var context = Context(
            [Place("p1"), Place("p2", setting: "outdoor")],
            rain: rainy,
            caps: new Dictionary<string, long>(StringComparer.Ordinal) { ["m1"] = 10_000 });
        var request = Request(Day(
            Stop("p9", "08:30", "09:30", Item("p1-m1")),
            Stop("p2", "09:35", "10:35", Item("p2-m1"))));

        var rules = ScheduleValidator.Validate(context, request, out _)
            .Select(violation => violation.Rule).ToArray();

        Assert.Contains("V1", rules);
        Assert.Contains("V3", rules);
        Assert.Contains("V4", rules);
        Assert.Contains("V5", rules);
        Assert.Equal(rules.OrderBy(rule => rule), rules);
    }
}
