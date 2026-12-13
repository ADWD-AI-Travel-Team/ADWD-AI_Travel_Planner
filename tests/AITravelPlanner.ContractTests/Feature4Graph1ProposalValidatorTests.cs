using System.Text.Json;
using System.Text.Json.Nodes;
using AITravelPlanner.Application.Graph1;
using Domain.Shared;

namespace AITravelPlanner.ContractTests;

public sealed class Feature4Graph1ProposalValidatorTests
{
    private static readonly string[] Pool = Enumerable.Range(1, 12).Select(i => $"p{i:000}").ToArray();
    private static readonly Graph1ProposalTraveler[] Travelers = [new("traveler-1", true), new("traveler-2", false)];
    private static readonly DateOnly[] Dates = [new(2026, 12, 20)];

    [Fact]
    public void Valid_proposal_accepts_unassigned_candidates_and_neutral_scores()
    {
        Assert.True(Validate(ValidProposal()).IsSuccess);
    }

    [Theory]
    [InlineData("out-of-pool")]
    [InlineData("duplicate")]
    [InlineData("missing-alias")]
    [InlineData("nonneutral-score")]
    [InlineData("unknown-property")]
    [InlineData("long-reason")]
    [InlineData("repeated-framework-place")]
    [InlineData("wrong-date")]
    [InlineData("empty-framework")]
    public void Invalid_proposals_are_rejected(string scenario)
    {
        var proposal = ValidProposal();
        var candidates = proposal["candidates"]!.AsArray();
        var first = candidates[0]!.AsObject();
        var day = proposal["dayFramework"]![0]!.AsObject();
        switch (scenario)
        {
            case "out-of-pool":
                first["placeId"] = "unknown";
                break;
            case "duplicate":
                candidates[1]!["placeId"] = "p001";
                break;
            case "missing-alias":
                first["scores"]!.AsArray().RemoveAt(1);
                break;
            case "nonneutral-score":
                first["scores"]![1]!["score"] = 6;
                break;
            case "unknown-property":
                first["budget"] = 10;
                break;
            case "long-reason":
                first["scores"]![0]!["reason"] = new string('x', 301);
                break;
            case "repeated-framework-place":
                day["evening"]!.AsArray().Add("p001");
                break;
            case "wrong-date":
                day["date"] = "2026-12-21";
                break;
            case "empty-framework":
                day["morning"]!.AsArray().Clear();
                break;
        }

        var result = Validate(proposal);
        Assert.True(result.IsFailure);
        Assert.Equal("https://ai-travel.example/problems/invalid-candidate-proposal", result.Error.Code);
    }

    private static Result Validate(JsonObject proposal)
        => Graph1ProposalValidator.Validate(JsonSerializer.SerializeToElement(proposal), Pool, Travelers, Dates);

    private static JsonObject ValidProposal()
    {
        var candidates = new JsonArray();
        foreach (var id in Pool.Take(8))
        {
            candidates.Add(new JsonObject
            {
                ["placeId"] = id,
                ["scores"] = new JsonArray(
                    new JsonObject { ["travelerAlias"] = "traveler-1", ["score"] = 8, ["reason"] = "Matches an interest." },
                    new JsonObject { ["travelerAlias"] = "traveler-2", ["score"] = 5, ["reason"] = "No interests provided." })
            });
        }
        return new JsonObject
        {
            ["candidates"] = candidates,
            ["dayFramework"] = new JsonArray(new JsonObject
            {
                ["date"] = "2026-12-20",
                ["morning"] = new JsonArray("p001"),
                ["afternoon"] = new JsonArray(),
                ["evening"] = new JsonArray()
            })
        };
    }
}
