using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AITravelPlanner.Application.Mcp;
using AITravelPlanner.Application.Graph1;
using Domain.Shared;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Configuration;

namespace AITravelPlanner.ContractTests;

public sealed class Feature4McpToolsHttpContractTests
{
    private const string Secret = "test-mcp-secret";
    private static readonly Guid KnownRunId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    [Fact]
    public async Task Missing_secret_is_rejected_before_run_lookup()
    {
        await using var host = new ProfileSearchMenuTestHost();
        using var client = host.CreateClient();
        using var response = await client.PostAsJsonAsync(
            "/mcp/tools",
            Request("get_profile", new { member = "group" }));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal(0, host.ToolService.AttemptCount);
        Assert.Equal(0, host.ProfileSearchMenuService.CallCount);
    }

    [Theory]
    [InlineData("")]
    [InlineData("wrong-secret")]
    public async Task Malformed_or_mismatched_secret_is_rejected_before_run_lookup(string secret)
    {
        await using var host = new ProfileSearchMenuTestHost();
        using var client = host.CreateClient();
        using var response = await SendAsync(
            client,
            "get_profile",
            """{"member":"group"}""",
            secret);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(0, host.ToolService.AttemptCount);
        Assert.Equal(0, host.ProfileSearchMenuService.CallCount);
    }

    [Fact]
    public async Task Unknown_run_is_not_disclosed_or_sent_to_a_tool()
    {
        await using var host = new ProfileSearchMenuTestHost();
        host.ToolService.RegisterFailure = ProblemError("run-not-found");
        using var client = host.CreateClient();
        using var response = await SendAsync(
            client,
            "get_profile",
            """{"member":"group"}""");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal(1, host.ToolService.AttemptCount);
        Assert.Equal(0, host.ProfileSearchMenuService.CallCount);

        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("owner", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("account", body, StringComparison.OrdinalIgnoreCase);
        using var document = JsonDocument.Parse(body);
        Assert.Equal("run-not-found", document.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Get_profile_group_returns_only_aliases_and_profile_hints()
    {
        await using var host = new ProfileSearchMenuTestHost();
        using var client = host.CreateClient();
        using var response = await SendAsync(
            client,
            "get_profile",
            """{"member":"group"}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("get_profile", document.RootElement.GetProperty("toolName").GetString());
        var members = document.RootElement.GetProperty("result").GetProperty("members");
        Assert.Equal(2, members.GetArrayLength());
        Assert.Equal("traveler-1", members[0].GetProperty("travelerAlias").GetString());
        Assert.Equal("traveler-2", members[1].GetProperty("travelerAlias").GetString());
        Assert.Equal("coffee", members[0].GetProperty("interests")[0].GetString());
        Assert.Equal("p001", members[0].GetProperty("visitedPlaceIds")[0].GetString());

        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("displayName", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("email", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("accountId", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("groupId", body, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("group", host.ProfileSearchMenuService.LastMember);
    }

    [Fact]
    public async Task Get_profile_alias_returns_only_the_requested_member()
    {
        await using var host = new ProfileSearchMenuTestHost();
        host.ProfileSearchMenuService.ProfileResult = new McpProfileResult(
            [new McpProfileMember("traveler-2", ["history"], [])]);
        using var client = host.CreateClient();
        using var response = await SendAsync(
            client,
            "get_profile",
            """{"member":"traveler-2"}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var member = Assert.Single(
            document.RootElement.GetProperty("result").GetProperty("members").EnumerateArray());
        Assert.Equal("traveler-2", member.GetProperty("travelerAlias").GetString());
        Assert.Empty(member.GetProperty("visitedPlaceIds").EnumerateArray());
        Assert.Equal("traveler-2", host.ProfileSearchMenuService.LastMember);
    }

    [Fact]
    public async Task Unknown_profile_alias_is_an_explicit_tool_data_error()
    {
        await using var host = new ProfileSearchMenuTestHost();
        host.ProfileSearchMenuService.ProfileFailure = ProblemError("tool-data-not-found");
        using var client = host.CreateClient();
        using var response = await SendAsync(
            client,
            "get_profile",
            """{"member":"traveler-unknown"}""");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal(1, host.ProfileSearchMenuService.CallCount);
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"member":null}""")]
    [InlineData("""{"member":4}""")]
    [InlineData("""{"member":"group","accountId":"forged"}""")]
    public async Task Get_profile_rejects_missing_or_untrusted_arguments(string arguments)
    {
        await using var host = new ProfileSearchMenuTestHost();
        using var client = host.CreateClient();
        using var response = await SendAsync(client, "get_profile", arguments);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(1, host.ToolService.AttemptCount);
        Assert.Equal(0, host.ProfileSearchMenuService.CallCount);
    }

    [Fact]
    public async Task Search_places_passes_all_supported_filters_and_returns_place_summaries()
    {
        await using var host = new ProfileSearchMenuTestHost();
        using var client = host.CreateClient();
        using var response = await SendAsync(
            client,
            "search_places",
            """{"type":"museum","district":"Quận 3","setting":"indoor","priceLevel":2,"date":"2026-12-20","time":"08:00"}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var search = Assert.IsType<McpPlaceSearchRequest>(host.ProfileSearchMenuService.LastSearch);
        Assert.Equal("museum", search.Type);
        Assert.Equal("Quận 3", search.District);
        Assert.Equal("indoor", search.Setting);
        Assert.Equal(2, search.PriceLevel);
        Assert.Equal("2026-12-20", search.Date);
        Assert.Equal("08:00", search.Time);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var place = Assert.Single(
            document.RootElement.GetProperty("result").GetProperty("items").EnumerateArray());
        Assert.Equal("p001", place.GetProperty("placeId").GetString());
        Assert.Equal("museum", place.GetProperty("category").GetString());
        Assert.True(place.GetProperty("planningEligibility").GetProperty("eligible").GetBoolean());
        Assert.False(place.TryGetProperty("menuItems", out _));
    }

    [Fact]
    public async Task Search_places_without_filters_is_valid_and_returns_empty_items()
    {
        await using var host = new ProfileSearchMenuTestHost();
        host.ProfileSearchMenuService.SearchResult = new McpPlaceSearchResult([]);
        using var client = host.CreateClient();
        using var response = await SendAsync(client, "search_places", "{}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(host.ProfileSearchMenuService.LastSearch!.Type);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Empty(document.RootElement.GetProperty("result").GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task Search_places_rejects_an_unpublished_catalog_filter()
    {
        await using var host = new ProfileSearchMenuTestHost();
        host.ProfileSearchMenuService.SearchFailure = ProblemError("invalid-tool-request");
        using var client = host.CreateClient();
        using var response = await SendAsync(
            client,
            "search_places",
            """{"type":"not-published"}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("not-published", host.ProfileSearchMenuService.LastSearch?.Type);
    }

    [Theory]
    [InlineData("""{"priceLevel":0}""")]
    [InlineData("""{"priceLevel":5}""")]
    [InlineData("""{"setting":"outside"}""")]
    [InlineData("""{"date":"2026-02-31"}""")]
    [InlineData("""{"time":"09:00"}""")]
    [InlineData("""{"type":"museum","unknown":true}""")]
    [InlineData("""{"time":"25:00","date":"2026-12-20"}""")]
    public async Task Search_places_rejects_invalid_or_unknown_arguments(string arguments)
    {
        await using var host = new ProfileSearchMenuTestHost();
        using var client = host.CreateClient();
        using var response = await SendAsync(client, "search_places", arguments);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(1, host.ToolService.AttemptCount);
        Assert.Null(host.ProfileSearchMenuService.LastSearch);
    }

    [Fact]
    public async Task Get_menu_candidate_shortlist_forwards_request_and_returns_all_menus()
    {
        await using var host = new ProfileSearchMenuTestHost();
        host.ProfileSearchMenuService.MenuResult = new McpMenuResult(
            Enumerable.Range(1, 8)
                .Select(index => new McpPlaceMenu(
                    $"p{index:D3}",
                    [new McpMenuItem($"p{index:D3}-m1", "Ticket", "ticket", index == 1 ? 0 : 10000)]))
                .ToArray());
        using var client = host.CreateClient();
        using var response = await SendAsync(
            client,
            "get_menu",
            """{"place":"candidate-shortlist"}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal("candidate-shortlist", host.ProfileSearchMenuService.LastPlace);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var places = document.RootElement.GetProperty("result").GetProperty("places");
        Assert.Equal(8, places.GetArrayLength());
        Assert.Equal("p001", places[0].GetProperty("placeId").GetString());
        Assert.Equal(0, places[0].GetProperty("items")[0].GetProperty("priceVnd").GetInt64());
        Assert.Equal("p008", places[7].GetProperty("placeId").GetString());
    }

    [Fact]
    public async Task Get_menu_candidate_proposal_not_ready_returns_conflict()
    {
        await using var host = new ProfileSearchMenuTestHost();
        host.ProfileSearchMenuService.MenuFailure = ProblemError("candidate-proposal-not-ready");
        using var client = host.CreateClient();
        using var response = await SendAsync(
            client,
            "get_menu",
            """{"place":"candidate-shortlist"}""");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("candidate-proposal-not-ready", document.RootElement.GetProperty("code").GetString());
        Assert.False(document.RootElement.TryGetProperty("result", out _));
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"place":""}""")]
    [InlineData("""{"place":null}""")]
    [InlineData("""{"place":"confirmed-selection"}""")]
    [InlineData("""{"place":"p001"}""")]
    [InlineData("""{"place":"confirmed-selection","scope":"all"}""")]
    [InlineData("""{"place":"p001","placeId":"p001"}""")]
    public async Task Get_menu_rejects_missing_or_unknown_arguments(string arguments)
    {
        await using var host = new ProfileSearchMenuTestHost();
        using var client = host.CreateClient();
        using var response = await SendAsync(client, "get_menu", arguments);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(1, host.ToolService.AttemptCount);
        Assert.Null(host.ProfileSearchMenuService.LastPlace);
    }

    [Fact]
    public async Task Stale_candidate_menu_fails_without_partial_result()
    {
        await using var host = new ProfileSearchMenuTestHost();
        host.ProfileSearchMenuService.MenuFailure = ProblemError("tool-data-not-found");
        using var client = host.CreateClient();
        using var response = await SendAsync(
            client,
            "get_menu",
            """{"place":"candidate-shortlist"}""");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.False(document.RootElement.TryGetProperty("result", out _));
    }

    [Fact]
    public async Task Malformed_tool_attempt_consumes_a_call()
    {
        await using var host = new ProfileSearchMenuTestHost();
        using var client = host.CreateClient();
        using var response = await SendAsync(client, "get_profile", """{"member":42}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(1, host.ToolService.AttemptCount);
    }

    [Fact]
    public async Task Thirteenth_tool_attempt_is_rejected_without_tool_execution()
    {
        await using var host = new ProfileSearchMenuTestHost();
        using var client = host.CreateClient();

        for (var index = 0; index < 12; index++)
        {
            using var response = await SendAsync(client, "get_profile", """{"member":"group"}""");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using var limitedResponse = await SendAsync(client, "get_profile", """{"member":"group"}""");
        Assert.Equal(HttpStatusCode.TooManyRequests, limitedResponse.StatusCode);
        Assert.Equal(13, host.ToolService.AttemptCount);
        Assert.Equal(12, host.ProfileSearchMenuService.CallCount);
    }

    [Fact]
    public async Task Unknown_tool_is_rejected_after_counting_the_attempt()
    {
        await using var host = new ProfileSearchMenuTestHost();
        using var client = host.CreateClient();
        using var response = await SendAsync(client, "arbitrary_database_query", "{}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("invalid-tool-request", document.RootElement.GetProperty("code").GetString());
        Assert.Equal(1, host.ToolService.AttemptCount);
        Assert.Equal(0, host.ProfileSearchMenuService.CallCount);
    }

    [Theory]
    [InlineData("""{"runId":"11111111-1111-1111-1111-111111111111","runId":"11111111-1111-1111-1111-111111111111","toolName":"get_profile","arguments":{"member":"group"}}""")]
    [InlineData("""{"runId":"11111111-1111-1111-1111-111111111111","toolName":"get_profile","arguments":{"member":"group"},"ownerId":"forged"}""")]
    public async Task Duplicate_or_unknown_envelope_properties_are_rejected(string body)
    {
        await using var host = new ProfileSearchMenuTestHost();
        using var client = host.CreateClient();
        using var response = await SendRawAsync(client, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(1, host.ToolService.AttemptCount);
        Assert.Equal(0, host.ProfileSearchMenuService.CallCount);
    }

    private static object Request(string toolName, object arguments)
        => new
        {
            runId = KnownRunId,
            toolName,
            arguments
        };

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        string toolName,
        string arguments,
        string? secret = Secret)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp/tools")
        {
            Content = new StringContent(
                $$"""{"runId":"{{KnownRunId:D}}","toolName":"{{toolName}}","arguments":{{arguments}}}""",
                Encoding.UTF8,
                "application/json")
        };
        if (secret is not null)
            request.Headers.Add("X-MCP-Secret-Key", secret);

        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> SendRawAsync(HttpClient client, string body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp/tools")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-MCP-Secret-Key", Secret);
        return await client.SendAsync(request);
    }

    private static Error ProblemError(string code)
        => new(
            $"https://ai-travel.example/problems/{code}",
            "Safe test detail.",
            code);

    private sealed class ProfileSearchMenuTestHost : WebApplicationFactory<Program>
    {
        public FakeProfileSearchMenuToolService ProfileSearchMenuService { get; } = new();
        public FakeMcpToolService ToolService { get; }

        public ProfileSearchMenuTestHost()
        {
            ToolService = new FakeMcpToolService(ProfileSearchMenuService);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Graph1:WorkerSecret"] = Secret,
                    ["MCP:SecretKey"] = "distinct-test-mcp-secret"
                }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IMcpToolService>();
                services.AddSingleton<IMcpToolService>(ToolService);
                services.RemoveAll<IGraph1McpGuard>();
                services.AddScoped<IGraph1McpGuard, Graph1McpTestGuard>();
                services.RemoveAll<IOptions<McpToolOptions>>();
                services.AddSingleton<IOptions<McpToolOptions>>(
                    Options.Create(new McpToolOptions { SecretKey = Secret }));
            });
        }

        public new HttpClient CreateClient()
        {
            var client = base.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost")
            });
            Graph1McpTestGuard.AddHeaders(client);
            return client;
        }
    }

    private sealed class FakeMcpToolService : IMcpToolService
    {
        private int attemptCount;
        private readonly FakeProfileSearchMenuToolService profileSearchMenuService;

        public FakeMcpToolService(FakeProfileSearchMenuToolService profileSearchMenuService)
        {
            this.profileSearchMenuService = profileSearchMenuService;
        }

        public int AttemptCount => Volatile.Read(ref attemptCount);
        public Error? RegisterFailure { get; set; }

        public Task<Result> RegisterAttemptAsync(Guid runId, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref attemptCount);
            if (RegisterFailure is { } failure)
                return Task.FromResult(Result.Failure(failure));
            if (AttemptCount > 12)
                return Task.FromResult(Result.Failure(ProblemError("tool-call-limit-reached")));
            return Task.FromResult(Result.Success());
        }

        public Task<Result<McpProfileResult>> GetProfileAsync(
            Guid runId,
            string member,
            CancellationToken cancellationToken)
            => profileSearchMenuService.GetProfileAsync(runId, member, cancellationToken);

        public Task<Result<McpPlaceSearchResult>> SearchPlacesAsync(
            Guid runId,
            McpPlaceSearchRequest request,
            CancellationToken cancellationToken)
            => profileSearchMenuService.SearchPlacesAsync(runId, request, cancellationToken);

        public Task<Result<McpMenuResult>> GetMenuAsync(
            Guid runId,
            string place,
            CancellationToken cancellationToken)
            => profileSearchMenuService.GetMenuAsync(runId, place, cancellationToken);

        public Task<Result<McpTravelResult>> GetTravelTimeAsync(
            Guid runId,
            McpTravelRequest request,
            CancellationToken cancellationToken)
            => Task.FromResult(Result.Success(new McpTravelResult([])));

        public Task<Result<McpWeatherResult>> GetWeatherAsync(
            Guid runId,
            McpWeatherRequest request,
            CancellationToken cancellationToken)
            => Task.FromResult(Result.Success(new McpWeatherResult([], [])));

        public Task<Result<McpCostResult>> ComputeCostAsync(
            Guid runId,
            IReadOnlyList<McpScheduleDay> days,
            CancellationToken cancellationToken)
            => Task.FromResult(Result.Success(new McpCostResult(0, [])));

        public Task<Result<McpValidationResult>> ValidatePlanAsync(
            Guid runId,
            IReadOnlyList<McpScheduleDay> days,
            CancellationToken cancellationToken)
            => Task.FromResult(Result.Success(new McpValidationResult(true, [])));
    }

    private sealed class FakeProfileSearchMenuToolService
    {
        private static readonly IReadOnlyDictionary<string, IReadOnlyList<McpOpeningPeriod>> Hours
            = new Dictionary<string, IReadOnlyList<McpOpeningPeriod>>
            {
                ["mon"] = [new McpOpeningPeriod("07:30", "17:30")]
            };

        public int CallCount { get; private set; }
        public string? LastMember { get; private set; }
        public McpPlaceSearchRequest? LastSearch { get; private set; }
        public string? LastPlace { get; private set; }
        public Error? MenuFailure { get; set; }
        public Error? ProfileFailure { get; set; }
        public Error? SearchFailure { get; set; }
        public McpProfileResult ProfileResult { get; set; } = new(
        [
            new McpProfileMember("traveler-1", ["coffee"], ["p001"]),
            new McpProfileMember("traveler-2", ["history"], [])
        ]);
        public McpPlaceSearchResult SearchResult { get; set; } = new([Place("p001")]);
        public McpMenuResult MenuResult { get; set; } = new(
        [
            new McpPlaceMenu("p001", [new McpMenuItem("p001-m1", "Ticket", "ticket", 60000)]),
            new McpPlaceMenu("p002", [new McpMenuItem("p002-m1", "Free entry", "ticket", 0)])
        ]);

        public Task<Result<McpProfileResult>> GetProfileAsync(
            Guid runId,
            string member,
            CancellationToken cancellationToken)
        {
            CallCount++;
            LastMember = member;
            if (ProfileFailure is { } failure)
                return Task.FromResult(Result.Failure<McpProfileResult>(failure));
            var result = member == "group"
                ? ProfileResult
                : new McpProfileResult(ProfileResult.Members
                    .Where(profile => profile.TravelerAlias == member)
                    .ToArray());
            return Task.FromResult(Result.Success(result));
        }

        public Task<Result<McpPlaceSearchResult>> SearchPlacesAsync(
            Guid runId,
            McpPlaceSearchRequest request,
            CancellationToken cancellationToken)
        {
            CallCount++;
            LastSearch = request;
            return SearchFailure is { } failure
                ? Task.FromResult(Result.Failure<McpPlaceSearchResult>(failure))
                : Task.FromResult(Result.Success(SearchResult));
        }

        public Task<Result<McpMenuResult>> GetMenuAsync(
            Guid runId,
            string place,
            CancellationToken cancellationToken)
        {
            CallCount++;
            LastPlace = place;
            return MenuFailure is { } failure
                ? Task.FromResult(Result.Failure<McpMenuResult>(failure))
                : Task.FromResult(Result.Success(MenuResult));
        }

        private static McpPlaceSummary Place(string placeId)
            => new(
                placeId,
                "Museum",
                null,
                "museum",
                "Museum",
                "Quận 3",
                "Public address",
                "Public description",
                ["history"],
                2,
                60000,
                "indoor",
                90,
                Hours,
                new McpPlanningEligibility(true, []));
    }
}
