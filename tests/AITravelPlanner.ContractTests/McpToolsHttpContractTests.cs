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

public sealed class McpToolsHttpContractTests
{
    private const string Secret = "test-mcp-secret";
    private static readonly string[] SingleFromPlaceIds = new[] { "p001" };
    private static readonly string[] SingleToPlaceIds = new[] { "p002" };
    private static readonly string[] PairedFromPlaceIds = new[] { "p001", "p002" };
    private static readonly string[] PairedToPlaceIds = new[] { "p002", "p003" };
    private static readonly string[] UnequalToPlaceIds = new[] { "p002" };

    [Fact]
    public async Task Missing_secret_is_unauthenticated()
    {
        await using var host = new McpTestHost();
        using var client = host.CreateHttpsClient();
        using var response = await client.PostAsJsonAsync(
            "/mcp/tools",
            new
            {
                runId = "11111111-1111-1111-1111-111111111111",
                toolName = "get_travel_time",
                arguments = new
                {
                    fromPlaceIds = SingleFromPlaceIds,
                    toPlaceIds = SingleToPlaceIds
                }
            });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var toolService = (FakeMcpToolService)host.Services.GetRequiredService<IMcpToolService>();
        Assert.Equal(0, toolService.AttemptCount);
    }

    [Fact]
    public async Task Authentication_precedes_content_type_validation()
    {
        await using var host = new McpTestHost();
        using var client = host.CreateHttpsClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp/tools")
        {
            Content = new StringContent("{", Encoding.UTF8, "text/plain")
        };

        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var toolService = (FakeMcpToolService)host.Services.GetRequiredService<IMcpToolService>();
        Assert.Equal(0, toolService.AttemptCount);
    }

    [Fact]
    public async Task Travel_time_arrays_are_index_paired()
    {
        await using var host = new McpTestHost();
        using var client = host.CreateHttpsClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp/tools")
        {
            Content = JsonContent.Create(new
            {
                runId = "11111111-1111-1111-1111-111111111111",
                toolName = "get_travel_time",
                arguments = new
                {
                    fromPlaceIds = PairedFromPlaceIds,
                    toPlaceIds = PairedToPlaceIds
                }
            })
        };
        request.Headers.Add("X-MCP-Secret-Key", Secret);

        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var durations = document.RootElement
            .GetProperty("result")
            .GetProperty("durations");
        Assert.Equal(2, durations.GetArrayLength());
        Assert.Equal("p001", durations[0].GetProperty("fromPlaceId").GetString());
        Assert.Equal("p003", durations[1].GetProperty("toPlaceId").GetString());
    }

    [Fact]
    public async Task Unequal_travel_arrays_are_rejected()
    {
        await using var host = new McpTestHost();
        using var client = host.CreateHttpsClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp/tools")
        {
            Content = JsonContent.Create(new
            {
                runId = "11111111-1111-1111-1111-111111111111",
                toolName = "get_travel_time",
                arguments = new
                {
                    fromPlaceIds = PairedFromPlaceIds,
                    toPlaceIds = UnequalToPlaceIds
                }
            })
        };
        request.Headers.Add("X-MCP-Secret-Key", Secret);

        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var toolService = (FakeMcpToolService)host.Services.GetRequiredService<IMcpToolService>();
        Assert.Equal(1, toolService.AttemptCount);
    }

    [Fact]
    public async Task Cost_response_contains_totals_without_budget_flags()
    {
        await using var host = new McpTestHost();
        using var client = host.CreateHttpsClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp/tools")
        {
            Content = JsonContent.Create(new
            {
                runId = "11111111-1111-1111-1111-111111111111",
                toolName = "compute_cost",
                arguments = new
                {
                    days = new[]
                    {
                        new
                        {
                            date = "2026-12-14",
                            stops = new[]
                            {
                                new
                                {
                                    placeId = "p001",
                                    startTime = "12:00",
                                    endTime = "13:00",
                                    items = new[]
                                    {
                                        new
                                        {
                                            travelerAlias = "traveler-1",
                                            itemId = "p001-m1",
                                            quantity = 1
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            })
        };
        request.Headers.Add("X-MCP-Secret-Key", Secret);

        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var result = document.RootElement.GetProperty("result");
        Assert.True(result.TryGetProperty("groupTotalVnd", out _));
        Assert.False(result.TryGetProperty("groupOverBudget", out _));
        var member = Assert.Single(result.GetProperty("members").EnumerateArray());
        Assert.True(member.TryGetProperty("totalVnd", out _));
        Assert.False(member.TryGetProperty("memberOverBudget", out _));
        Assert.False(member.TryGetProperty("lowestGroupCapExceeded", out _));
    }

    [Theory]
    [InlineData("get_profile", """{"member":"group"}""")]
    [InlineData("search_places", """{"type":"museum"}""")]
    [InlineData("get_menu", """{"place":"candidate-shortlist"}""")]
    public async Task Profile_search_and_menu_tools_are_unavailable_until_implemented(
        string toolName,
        string argumentsJson)
    {
        await using var host = new McpTestHost();
        using var client = host.CreateHttpsClient();
        var arguments = JsonSerializer.Deserialize<JsonElement>(argumentsJson);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp/tools")
        {
            Content = JsonContent.Create(new
            {
                runId = "11111111-1111-1111-1111-111111111111",
                toolName,
                arguments
            })
        };
        request.Headers.Add("X-MCP-Secret-Key", Secret);

        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.NotImplemented, response.StatusCode);
    }

    [Fact]
    public async Task Unsupported_tool_is_rejected()
    {
        await using var host = new McpTestHost();
        using var client = host.CreateHttpsClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp/tools")
        {
            Content = JsonContent.Create(new
            {
                runId = "11111111-1111-1111-1111-111111111111",
                toolName = "arbitrary_database_query",
                arguments = new { }
            })
        };
        request.Headers.Add("X-MCP-Secret-Key", Secret);

        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var toolService = (FakeMcpToolService)host.Services.GetRequiredService<IMcpToolService>();
        Assert.Equal(1, toolService.AttemptCount);
    }

    [Fact]
    public async Task Service_result_failure_uses_shared_api_controller_mapping()
    {
        await using var host = new McpTestHost();
        var toolService = (FakeMcpToolService)host.Services.GetRequiredService<IMcpToolService>();
        toolService.TravelFailure = new Error(
            "https://ai-travel.example/problems/tool-data-unavailable",
            "The authoritative travel matrix is unavailable.",
            "tool-data-unavailable");
        using var client = host.CreateHttpsClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp/tools")
        {
            Content = JsonContent.Create(new
            {
                runId = "11111111-1111-1111-1111-111111111111",
                toolName = "get_travel_time",
                arguments = new
                {
                    fromPlaceIds = SingleFromPlaceIds,
                    toPlaceIds = SingleToPlaceIds
                }
            })
        };
        request.Headers.Add("X-MCP-Secret-Key", Secret);

        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(1, toolService.TravelCallCount);
    }

    private sealed class McpTestHost : WebApplicationFactory<Program>
    {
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
                services.AddSingleton<IMcpToolService, FakeMcpToolService>();
                services.RemoveAll<IGraph1McpGuard>();
                services.AddScoped<IGraph1McpGuard, Graph1McpTestGuard>();
                services.RemoveAll<IOptions<McpToolOptions>>();
                services.AddSingleton<IOptions<McpToolOptions>>(
                    Options.Create(new McpToolOptions
                    {
                        SecretKey = Secret
                    }));
            });
        }

        public HttpClient CreateHttpsClient()
        {
            var client = CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                AllowAutoRedirect = false
            });
            Graph1McpTestGuard.AddHeaders(client);
            return client;
        }
    }

    private sealed class FakeMcpToolService : IMcpToolService
    {
        private int attemptCount;
        private int travelCallCount;

        public int AttemptCount => Volatile.Read(ref attemptCount);
        public int TravelCallCount => Volatile.Read(ref travelCallCount);
        public Error? TravelFailure { get; set; }

        public Task<Result> RegisterAttemptAsync(Guid runId, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref attemptCount);
            return Task.FromResult(Result.Success());
        }

        public Task<Result<McpProfileResult>> GetProfileAsync(
            Guid runId,
            string member,
            CancellationToken cancellationToken)
            => Task.FromResult(NotImplemented<McpProfileResult>());

        public Task<Result<McpPlaceSearchResult>> SearchPlacesAsync(
            Guid runId,
            McpPlaceSearchRequest request,
            CancellationToken cancellationToken)
            => Task.FromResult(NotImplemented<McpPlaceSearchResult>());

        public Task<Result<McpMenuResult>> GetMenuAsync(
            Guid runId,
            string place,
            CancellationToken cancellationToken)
            => Task.FromResult(NotImplemented<McpMenuResult>());

        public Task<Result<McpTravelResult>> GetTravelTimeAsync(
            Guid runId,
            McpTravelRequest request,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref travelCallCount);
            if (TravelFailure is { } failure)
            {
                return Task.FromResult(Result.Failure<McpTravelResult>(failure));
            }

            var durations = request.FromPlaceIds
                .Zip(request.ToPlaceIds, (from, to) =>
                    new McpTravelDuration(from, to, 25))
                .ToArray();
            return Task.FromResult(Result.Success(new McpTravelResult(durations)));
        }

        public Task<Result<McpWeatherResult>> GetWeatherAsync(
            Guid runId,
            McpWeatherRequest request,
            CancellationToken cancellationToken)
            => Task.FromResult(Result.Success(new McpWeatherResult(
                [new McpWeatherDay(
                    request.StartDate,
                    Enumerable.Repeat(0, 24).ToArray())],
                [])));

        public Task<Result<McpCostResult>> ComputeCostAsync(
            Guid runId,
            IReadOnlyList<McpScheduleDay> days,
            CancellationToken cancellationToken)
            => Task.FromResult(Result.Success(new McpCostResult(
                0,
                [new McpMemberCost("traveler-1", 0)])));

        public Task<Result<McpValidationResult>> ValidatePlanAsync(
            Guid runId,
            IReadOnlyList<McpScheduleDay> days,
            CancellationToken cancellationToken)
            => Task.FromResult(Result.Success(new McpValidationResult(true, [])));

        private static Result<T> NotImplemented<T>()
            => Result.Failure<T>(new Error(
                "https://ai-travel.example/problems/tool-not-implemented",
                "The tool is not implemented.",
                "tool-not-implemented"));
    }
}
