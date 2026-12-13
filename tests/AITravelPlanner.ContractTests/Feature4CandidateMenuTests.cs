using System.Text.Json;
using AITravelPlanner.Domain.Places;
using AITravelPlanner.Infrastructure.Mcp;
using Domain.Entities;

namespace AITravelPlanner.ContractTests;

public sealed class Feature4CandidateMenuTests
{
    private static readonly string[] ExpectedFirstPlaceItemIds = ["p001-m1", "p001-m2"];

    [Fact]
    public void Shortlist_reads_only_distinct_proposed_places_from_search_pool()
    {
        var proposed = Enumerable.Range(1, 8).Reverse().Select(id => $"p{id:D3}").ToArray();
        var run = CreateRun(proposed, [.. proposed, "p009"]);

        var result = CandidateMenu.ReadPlaceIds(run);

        Assert.True(result.IsSuccess);
        Assert.Equal(Enumerable.Range(1, 8).Select(id => $"p{id:D3}"), result.Value);
    }

    [Fact]
    public void Missing_or_malformed_proposal_is_not_ready()
    {
        var ids = Enumerable.Range(1, 8).Select(id => $"p{id:D3}").ToArray();
        var missing = CreateRun(ids, ids);
        missing.Candidates = null;
        var duplicate = CreateRun([.. ids.Take(7), ids[0]], ids);
        var outsidePool = CreateRun([.. ids.Take(7), "p099"], ids);
        var tooShort = CreateRun(ids.Take(7).ToArray(), ids);
        var invalidEntry = CreateRun(ids, ids);
        invalidEntry.Candidates = JsonSerializer.SerializeToElement(new { candidates = ids });
        var tooLongIds = Enumerable.Range(1, 13).Select(id => $"p{id:D3}").ToArray();
        var tooLong = CreateRun(tooLongIds, tooLongIds);
        var duplicateProperty = CreateRun(ids, ids);
        using var malformed = JsonDocument.Parse(
            """{"candidates":[],"candidates":[]}""");
        duplicateProperty.Candidates = malformed.RootElement.Clone();

        foreach (var run in new[] { missing, duplicate, outsidePool, tooShort, tooLong, invalidEntry, duplicateProperty })
        {
            var result = CandidateMenu.ReadPlaceIds(run);
            Assert.True(result.IsFailure);
            Assert.Equal("candidate-proposal-not-ready", result.Error.Title);
        }
    }

    [Fact]
    public void Maximum_twelve_distinct_candidates_are_accepted()
    {
        var ids = Enumerable.Range(1, 12).Select(id => $"p{id:D3}").ToArray();
        var result = CandidateMenu.ReadPlaceIds(CreateRun(ids, ids));

        Assert.True(result.IsSuccess);
        Assert.Equal(ids, result.Value);
    }

    [Fact]
    public void Menu_returns_complete_sorted_items_only_for_proposed_places()
    {
        var ids = Enumerable.Range(1, 8).Select(id => $"p{id:D3}").ToArray();
        var catalog = Enumerable.Range(1, 9).Select(id => ReferenceFixture.Valid(id)).ToArray();
        catalog[0] = catalog[0] with
        {
            MenuItems =
            [
                new CatalogMenuItem("p001-m2", "Drink", "drink", 10000),
                new CatalogMenuItem("p001-m1", "Free entry", "ticket", 0)
            ]
        };

        var result = CandidateMenu.Build(ids, catalog);

        Assert.True(result.IsSuccess);
        Assert.Equal(ids, result.Value.Places.Select(place => place.PlaceId));
        Assert.Equal(ExpectedFirstPlaceItemIds, result.Value.Places[0].Items.Select(item => item.ItemId));
        Assert.Equal(0, result.Value.Places[0].Items[0].PriceVnd);
        Assert.DoesNotContain(result.Value.Places, place => place.PlaceId == "p009");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Missing_or_ineligible_place_fails_the_whole_menu(bool missing)
    {
        var ids = Enumerable.Range(1, 8).Select(id => $"p{id:D3}").ToArray();
        var catalog = Enumerable.Range(1, missing ? 7 : 8)
            .Select(id => ReferenceFixture.Valid(id))
            .ToArray();
        if (!missing)
            catalog[7] = catalog[7] with { PlanningRestricted = true };

        var result = CandidateMenu.Build(ids, catalog);

        Assert.True(result.IsFailure);
        Assert.Equal("tool-data-not-found", result.Error.Title);
    }

    private static AgentRun CreateRun(string[] proposed, string[] pool)
        => new()
        {
            CandidatePool = JsonSerializer.SerializeToElement(pool),
            Candidates = JsonSerializer.SerializeToElement(new
            {
                candidates = proposed.Select(id => new { placeId = id })
            })
        };
}
