using System.Text.Json;
using AITravelPlanner.Application.Graph1;
using AITravelPlanner.Infrastructure.Graph1;
using Application.Abstractions.Storage;
using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AITravelPlanner.ContractTests;

public sealed class Feature4Graph1PlacesConfirmedHandoffTests(Graph1PostgresFixture fixture)
    : IClassFixture<Graph1PostgresFixture>
{
    private static readonly string[] ConfirmedPlaceIds = ["p001"];
    private static readonly string[] CandidatePlaceIds = ["p001", "p002"];
    private static readonly string[] TravelerInterests = ["history"];
    private static readonly string[] Weekdays = ["mon", "tue", "wed", "thu", "fri", "sat", "sun"];

    [Fact]
    public async Task Confirmed_run_is_published_as_group_context_and_confirmed_places_assets()
    {
        await using var dbContext = fixture.CreateDbContext();
        var runId = await SeedRunAsync(dbContext, "candidates_confirmed");
        var store = new RecordingJsonAssetStore();

        await new Graph1ConfirmedHandoff(dbContext, store).HandoffAsync(runId, CancellationToken.None);

        Assert.Equal(2, store.Uploads.Count);
        var groupContext = Assert.Single(
            store.Uploads,
            upload => upload.PublicId == $"{runId:D}_group_context.json").Payload;
        Assert.Equal(runId.ToString("D"), groupContext.GetProperty("runId").GetString());
        var tripRequest = groupContext.GetProperty("tripRequest");
        Assert.Equal("2026-12-20", tripRequest.GetProperty("dates")[0].GetString());
        Assert.Equal("p001", tripRequest.GetProperty("startingPlaceId").GetString());
        Assert.Equal("traveler-1", groupContext.GetProperty("travelerAliases")[0].GetString());
        var interests = groupContext.GetProperty("travelerInterests")[0];
        Assert.Equal("traveler-1", interests.GetProperty("travelerAlias").GetString());
        Assert.Equal("history", interests.GetProperty("interests")[0].GetString());
        Assert.Equal(500_000, groupContext.GetProperty("memberCaps").GetProperty("traveler-1").GetInt64());
        Assert.Equal(1_000_000, groupContext.GetProperty("groupBudgetVnd").GetInt64());
        Assert.Equal(3, groupContext.GetProperty("toolCalls").GetInt32());
        Assert.Equal(1, groupContext.GetProperty("repairRounds").GetInt32());
        Assert.Equal(8, groupContext.GetProperty("activeExecutionMs").GetInt64());

        var confirmedPlaces = Assert.Single(
            store.Uploads,
            upload => upload.PublicId == $"{runId:D}_confirmed_places").Payload;
        Assert.Equal(runId.ToString("D"), confirmedPlaces.GetProperty("runId").GetString());
        Assert.Equal("candidates_confirmed", confirmedPlaces.GetProperty("status").GetString());
        var candidates = confirmedPlaces.GetProperty("candidates");
        Assert.Equal(2, candidates.GetArrayLength());
        var museum = candidates[0];
        Assert.Equal("p001", museum.GetProperty("placeId").GetString());
        Assert.Equal("Museum One", museum.GetProperty("name").GetString());
        Assert.Equal("museum", museum.GetProperty("category").GetString());
        Assert.Equal("District 1", museum.GetProperty("district").GetString());
        Assert.Equal("indoor", museum.GetProperty("indoorOutdoor").GetString());
        Assert.Equal(JsonValueKind.Object, museum.GetProperty("openingHours").ValueKind);
        Assert.Equal(1, museum.GetProperty("priceLevel").GetInt32());
        var items = museum.GetProperty("items");
        Assert.Equal(2, items.GetArrayLength());
        Assert.Equal("p001-m1", items[0].GetProperty("itemId").GetString());
        Assert.Equal("Entry", items[0].GetProperty("displayName").GetString());
        Assert.Equal(50_000, items[0].GetProperty("unitPriceVnd").GetInt64());
        Assert.Equal("p001-m2", items[1].GetProperty("itemId").GetString());
        Assert.False(candidates[1].TryGetProperty("priceLevel", out _));
        var confirmation = confirmedPlaces.GetProperty("confirmation");
        Assert.Equal("p001", confirmation.GetProperty("selectedPlaceIds")[0].GetString());
        Assert.Equal("p001", confirmation.GetProperty("pinnedPlaceIds")[0].GetString());
    }

    [Fact]
    public async Task Confirming_a_selection_enqueues_one_places_confirmed_outbox_message()
    {
        await using var dbContext = fixture.CreateDbContext();
        var runId = await SeedRunAsync(dbContext, "awaiting_candidate_confirmation");
        var selection = JsonSerializer.SerializeToElement(new
        {
            selectedPlaceIds = ConfirmedPlaceIds,
            pinnedPlaceIds = ConfirmedPlaceIds
        });

        var result = await new Graph1RunAccess(dbContext).ConfirmAsync(
            fixture.AccountId, fixture.SessionId, runId, selection, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var messages = await dbContext.OutboxMessages.AsNoTracking()
            .Where(message => message.Type.Contains(nameof(PlacesConfirmedIntegrationEvent)))
            .ToArrayAsync();
        var message = Assert.Single(messages);
        Assert.Null(message.ProcessedOnUtc);
        using var payload = JsonDocument.Parse(message.PayLoad);
        Assert.Equal(runId, payload.RootElement.GetProperty("RunId").GetGuid());
    }

    private async Task<Guid> SeedRunAsync(AppDbContext dbContext, string status)
    {
        var session = new PlanningSession
        {
            OwnerAccountId = fixture.AccountId,
            GroupId = fixture.GroupId,
            Dates = JsonSerializer.SerializeToElement(new[] { new DateOnly(2026, 12, 20) }),
            DailyStart = new TimeOnly(9, 0),
            DailyEnd = new TimeOnly(21, 0),
            StartingPlaceId = "p001",
            ClientSubmissionId = Guid.NewGuid(),
            CreationFingerprint = "{}",
            TotalBudgetVnd = 1_000_000
        };
        session.Members.Add(new PlanningMember
        {
            PlanningSessionId = session.PlanningSessionId,
            AccountId = session.OwnerAccountId,
            TravelerAlias = "traveler-1",
            CapVnd = 500_000,
            ProfileSnapshot = JsonSerializer.SerializeToElement(new
            {
                interests = TravelerInterests,
                visitedPlaceIds = Array.Empty<string>()
            })
        });
        var version = Guid.NewGuid();
        var run = new AgentRun
        {
            PlanningSessionId = session.PlanningSessionId,
            Status = status,
            CandidatePool = JsonSerializer.SerializeToElement(CandidatePlaceIds),
            Candidates = JsonSerializer.SerializeToElement(new
            {
                candidates = new[]
                {
                    new
                    {
                        placeId = "p001",
                        scores = new[] { new { travelerAlias = "traveler-1", score = 8, reason = "Matches history." } }
                    },
                    new
                    {
                        placeId = "p002",
                        scores = new[] { new { travelerAlias = "traveler-1", score = 6, reason = "Nearby." } }
                    }
                },
                dayFramework = new[]
                {
                    new
                    {
                        date = "2026-12-20",
                        morning = ConfirmedPlaceIds,
                        afternoon = Array.Empty<string>(),
                        evening = Array.Empty<string>()
                    }
                }
            }),
            CandidateCatalogSnapshot = JsonSerializer.SerializeToElement(new object[]
            {
                new
                {
                    placeId = "p001",
                    name = "Museum One",
                    category = "museum",
                    district = "District 1",
                    address = "Address 1",
                    indoorOutdoor = "indoor",
                    openingHours = OpeningHours(),
                    priceLevel = (int?)1
                },
                new
                {
                    placeId = "p002",
                    name = "Gallery Two",
                    category = "gallery",
                    district = "District 3",
                    address = "Address 2",
                    indoorOutdoor = "outdoor",
                    openingHours = OpeningHours(),
                    priceLevel = (int?)null
                }
            }),
            CandidateMenuSnapshot = JsonSerializer.SerializeToElement(new
            {
                places = new[]
                {
                    new
                    {
                        placeId = "p001",
                        items = new[]
                        {
                            new { itemId = "p001-m2", name = "Audio guide", kind = "addon", priceVnd = 20_000L },
                            new { itemId = "p001-m1", name = "Entry", kind = "ticket", priceVnd = 50_000L }
                        }
                    },
                    new
                    {
                        placeId = "p002",
                        items = new[]
                        {
                            new { itemId = "p002-m1", name = "Entry", kind = "ticket", priceVnd = 40_000L }
                        }
                    }
                }
            }),
            CandidateProposalVersion = version,
            StagedProposalVersion = version,
            ConfirmedSelection = status == "candidates_confirmed"
                ? JsonSerializer.SerializeToElement(new
                {
                    selectedPlaceIds = ConfirmedPlaceIds,
                    pinnedPlaceIds = ConfirmedPlaceIds
                })
                : null,
            ToolCallCount = 3,
            RepairRoundCount = 1,
            ActiveDurationMilliseconds = 8
        };
        dbContext.PlanningSessions.Add(session);
        dbContext.AgentRuns.Add(run);
        await dbContext.SaveChangesAsync();
        return run.RunId;
    }

    private static Dictionary<string, object[]> OpeningHours()
        => Weekdays
            .ToDictionary(
                day => day,
                _ => new object[] { new { opensAt = "09:00", closesAt = "21:00" } });

    private sealed class RecordingJsonAssetStore : IJsonAssetStore
    {
        public List<(string PublicId, JsonElement Payload)> Uploads { get; } = [];

        public Task UploadAsync(
            string publicId,
            JsonElement payload,
            CancellationToken cancellationToken)
        {
            Uploads.Add((publicId, payload.Clone()));
            return Task.CompletedTask;
        }
    }
}
