using AITravelPlanner.Domain.Places;
using AITravelPlanner.Infrastructure.Places;

namespace AITravelPlanner.ContractTests;

public sealed class RepresentativePlacesTests
{
    [Fact]
    public void Select_interleaves_categories_before_any_category_repeats()
    {
        var places = new List<PlaceCatalogRecord>();
        for (var index = 1; index <= 12; index++)
            places.Add(CreatePlace($"p{index:000}", "museum", "Quận 1", "indoor"));
        for (var index = 13; index <= 20; index++)
            places.Add(CreatePlace($"p{index:000}", "landmark", "Quận 1", "outdoor"));
        for (var index = 21; index <= 26; index++)
            places.Add(CreatePlace($"p{index:000}", "cafe", "Quận 3", "indoor"));

        var selected = RepresentativePlaces.Select(places, 9);

        Assert.Equal(
            ["cafe", "landmark", "museum", "cafe", "landmark", "museum", "cafe", "landmark", "museum"],
            selected.Select(place => place.Category));
    }

    [Fact]
    public void Select_is_deterministic_and_independent_of_input_order()
    {
        var places = new List<PlaceCatalogRecord>
        {
            CreatePlace("p003", "museum", "Quận 1", "indoor"),
            CreatePlace("p001", "museum", "Quận 1", "indoor"),
            CreatePlace("p002", "cafe", "Quận 3", "indoor"),
            CreatePlace("p004", "cafe", "Quận 1", "outdoor")
        };

        var forward = RepresentativePlaces.Select(places, 4);
        var reversed = RepresentativePlaces.Select(places.AsEnumerable().Reverse(), 4);

        Assert.Equal(forward.Select(place => place.SourcePlaceId), reversed.Select(place => place.SourcePlaceId));
        Assert.Equal(["p004", "p002", "p001", "p003"], forward.Select(place => place.SourcePlaceId));
    }

    [Fact]
    public void Select_returns_everything_when_limit_exceeds_the_catalog()
    {
        var places = new[]
        {
            CreatePlace("p002", "museum", "Quận 1", "indoor"),
            CreatePlace("p001", "cafe", "Quận 1", "indoor")
        };

        var selected = RepresentativePlaces.Select(places, 50);

        Assert.Equal(["p001", "p002"], selected.Select(place => place.SourcePlaceId));
    }

    [Fact]
    public void Select_returns_empty_for_a_zero_limit()
    {
        var selected = RepresentativePlaces.Select(
            [CreatePlace("p001", "museum", "Quận 1", "indoor")],
            0);

        Assert.Empty(selected);
    }

    private static PlaceCatalogRecord CreatePlace(
        string id,
        string category,
        string district,
        string indoorOutdoor)
        => new(
            id,
            $"Place {id}",
            null,
            category,
            category,
            district,
            "Address",
            "Description",
            10.77m,
            106.69m,
            "poi",
            2,
            0,
            indoorOutdoor,
            60,
            CatalogDataState.Valid,
            new WeeklyOpeningHours(
                Enum.GetValues<DayOfWeek>().ToDictionary(
                    day => day,
                    _ => (IReadOnlyList<OpeningPeriod>)[])),
            null,
            CatalogDataState.Valid,
            [new CatalogMenuItem($"{id}-m1", "Ticket", "ticket", 0)],
            [],
            ["history"],
            [],
            "published",
            true,
            false,
            false);
}
