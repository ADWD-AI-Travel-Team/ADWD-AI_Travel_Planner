using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AITravelPlanner.Application.Auth;
using AITravelPlanner.Application.Mcp;
using Domain.Shared;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace AITravelPlanner.ContractTests;

public sealed class Feature4Graph1SecurityHttpContractTests
{
    private const string RunId = "22222222-2222-4222-8222-222222222222";
    private const string SessionId = "11111111111111111111111111111111";
    private const string CreatePath = "/agent/runs";
    private const string RunPath = $"/agent/runs/{RunId}";
    private const string ConfirmationPath = $"{RunPath}/candidate-confirmations";
    private const string InternalPath = $"/internal/agent/runs/{RunId}";
    private const string IdempotencyKey = "33333333-3333-4333-8333-333333333333";
    private const string InvalidWorkerSecret = "invalid-worker-secret";
    private const string WorkerSecret = "graph1-test-worker-secret";
    private static readonly string[] MorningPlaces = ["p001"];

    [Fact]
    public async Task Mcp_tool_requires_a_run_capability_before_reserving_a_tool_slot()
    {
        await using var host = new Graph1SecurityTestHost();
        using var client = host.CreateHttpsClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp/tools")
        {
            Content = JsonContent.Create(new
            {
                runId = RunId,
                toolName = "get_profile",
                arguments = new { member = "group" }
            })
        };
        request.Headers.Add("X-MCP-Secret-Key", WorkerSecret);
        request.Headers.Add("X-Lease-Id", "66666666-6666-4666-8666-666666666666");
        request.Headers.Add("X-Fencing-Token", "1");

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "unauthenticated", false);
        Assert.Equal(0, host.ToolService.AttemptCount);
        Assert.Equal(0, host.ToolService.ProfileCallCount);
    }

    [Theory]
    [InlineData("POST", CreatePath)]
    [InlineData("GET", RunPath)]
    [InlineData("POST", ConfirmationPath)]
    public async Task Public_endpoints_require_a_session(string method, string path)
    {
        await using var host = new Graph1SecurityTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client, authenticated: false);
        using var request = PublicRequest(method, path);
        if (method == "POST")
        {
            request.Headers.Add("Cookie", csrf.Cookie);
            request.Headers.Add("X-CSRF-TOKEN", csrf.Token);
        }

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "unauthenticated", true);
    }

    [Theory]
    [InlineData(CreatePath)]
    [InlineData(ConfirmationPath)]
    public async Task Public_mutations_reject_a_missing_csrf_token(string path)
    {
        await using var host = new Graph1SecurityTestHost();
        using var client = host.CreateHttpsClient();
        using var request = PublicRequest("POST", path);
        request.Headers.Add("Cookie", $"session_id={SessionId}");

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "security-validation-failed", true);
    }

    [Theory]
    [InlineData(CreatePath)]
    [InlineData(ConfirmationPath)]
    public async Task Public_mutations_reject_an_invalid_csrf_token(string path)
    {
        await using var host = new Graph1SecurityTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client, authenticated: true);
        using var request = PublicRequest("POST", path);
        request.Headers.Add("Cookie", $"{csrf.Cookie}; session_id={SessionId}");
        request.Headers.Add("X-CSRF-TOKEN", "invalid-csrf-token");

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "security-validation-failed", true);
    }

    [Theory]
    [InlineData(CreatePath)]
    [InlineData(ConfirmationPath)]
    public async Task Public_mutations_reject_a_disallowed_origin(string path)
    {
        await using var host = new Graph1SecurityTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client, authenticated: true);
        using var request = PublicRequest("POST", path);
        request.Headers.Add("Cookie", $"{csrf.Cookie}; session_id={SessionId}");
        request.Headers.Add("X-CSRF-TOKEN", csrf.Token);
        request.Headers.Add("Origin", "https://untrusted.example");

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "security-validation-failed", true);
    }

    [Theory]
    [InlineData("POST", "/claims", false)]
    [InlineData("POST", "/claims", true)]
    [InlineData("POST", "/lease-renewals", false)]
    [InlineData("POST", "/lease-renewals", true)]
    [InlineData("GET", "/context", false)]
    [InlineData("GET", "/context", true)]
    [InlineData("POST", "/proposal", false)]
    [InlineData("POST", "/proposal", true)]
    [InlineData("POST", "/candidate-completions", false)]
    [InlineData("POST", "/candidate-completions", true)]
    [InlineData("POST", "/failures", false)]
    [InlineData("POST", "/failures", true)]
    public async Task Internal_endpoints_require_worker_authentication(
        string method,
        string suffix,
        bool sendInvalidSecret)
    {
        await using var host = new Graph1SecurityTestHost();
        using var client = host.CreateHttpsClient();
        using var request = InternalRequest(method, suffix);
        if (sendInvalidSecret)
        {
            request.Headers.Add("X-MCP-Secret-Key", InvalidWorkerSecret);
        }

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "service-unauthenticated", false);
        Assert.NotEmpty(response.Headers.WwwAuthenticate);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(InvalidWorkerSecret, body, StringComparison.Ordinal);
    }

    private static HttpRequestMessage PublicRequest(string method, string path)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (method == "POST")
        {
            var body = path == CreatePath
                ? """
                  {"dates":["2026-12-20"],"dailyWindow":{"startTime":"09:00","endTime":"21:00"},"startingPlaceId":"p001"}
                  """
                : """{"selectedPlaceIds":["p001"],"pinnedPlaceIds":[]}""";
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            if (path == CreatePath)
            {
                request.Headers.Add("Idempotency-Key", IdempotencyKey);
            }
        }

        return request;
    }

    private static HttpRequestMessage InternalRequest(string method, string suffix)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), InternalPath + suffix);
        if (method != "POST")
        {
            return request;
        }

        var body = suffix switch
        {
            "/claims" => """{"commandId":"44444444-4444-4444-8444-444444444444"}""",
            "/lease-renewals" => "{}",
            "/proposal" => JsonSerializer.Serialize(new
            {
                candidates = Enumerable.Range(1, 8).Select(id => new
                {
                    placeId = $"p{id:D3}",
                    scores = new[]
                    {
                        new { travelerAlias = "traveler-1", score = 5, reason = "No interests were provided." }
                    }
                }),
                dayFramework = new[]
                {
                    new
                    {
                        date = "2026-12-20",
                        morning = MorningPlaces,
                        afternoon = Array.Empty<string>(),
                        evening = Array.Empty<string>()
                    }
                }
            }),
            "/candidate-completions" =>
                """{"proposalVersion":"55555555-5555-4555-8555-555555555555"}""",
            "/failures" => """{"code":"worker-interrupted"}""",
            _ => throw new ArgumentOutOfRangeException(nameof(suffix))
        };
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        return request;
    }

    private static async Task<(string Token, string Cookie)> GetCsrfAsync(
        HttpClient client,
        bool authenticated)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/auth/csrf");
        if (authenticated)
        {
            request.Headers.Add("Cookie", $"session_id={SessionId}");
        }

        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var token = document.RootElement.GetProperty("requestToken").GetString()
            ?? throw new InvalidOperationException("Missing CSRF token.");
        var cookie = string.Join(
            "; ",
            response.Headers.GetValues("Set-Cookie")
                .Select(value => value.Split(';', 2)[0]));
        Assert.False(string.IsNullOrEmpty(cookie));
        return (token, cookie);
    }

    private static async Task AssertProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedCode,
        bool checkPublicType)
    {
        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var problem = document.RootElement;
        Assert.Equal((int)expectedStatus, problem.GetProperty("status").GetInt32());
        Assert.Equal(expectedCode, problem.GetProperty("code").GetString());
        Assert.Equal(JsonValueKind.String, problem.GetProperty("type").ValueKind);
        Assert.Equal(JsonValueKind.String, problem.GetProperty("title").ValueKind);
        Assert.Equal(JsonValueKind.String, problem.GetProperty("detail").ValueKind);
        Assert.Equal(JsonValueKind.String, problem.GetProperty("instance").ValueKind);
        if (checkPublicType)
        {
            Assert.Equal($"https://ai-travel.example/problems/{expectedCode}", problem.GetProperty("type").GetString());
        }
    }

    private sealed class Graph1SecurityTestHost : WebApplicationFactory<Program>
    {
        public FakeMcpToolService ToolService { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, configuration) =>
            {
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Auth:FrontendOrigin"] = "https://frontend.example",
                    ["Graph1:WorkerSecret"] = WorkerSecret,
                    ["MCP:SecretKey"] = "distinct-test-mcp-secret",
                    ["ConnectionStrings:DefaultConnection"] =
                        "Host=127.0.0.1;Database=graph1_contract_tests;Username=test;Password=test"
                });
            });
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IAuthService>();
                services.AddSingleton<IAuthService, TestAuthService>();
                services.RemoveAll<IMcpToolService>();
                services.AddSingleton<IMcpToolService>(ToolService);
                services.RemoveAll<IOptions<McpToolOptions>>();
                services.AddSingleton<IOptions<McpToolOptions>>(
                    Options.Create(new McpToolOptions { SecretKey = WorkerSecret }));
            });
        }

        public HttpClient CreateHttpsClient() => CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = false
        });
    }

    private sealed class TestAuthService : IAuthService
    {
        public Task<Guid?> GetAccountIdForSessionAsync(
            string? sessionId,
            CancellationToken cancellationToken)
            => Task.FromResult<Guid?>(
                sessionId == SessionId
                    ? Guid.Parse("11111111-1111-1111-1111-111111111111")
                    : null);

        public Task<AuthResult> RegisterAsync(
            CreateAccountRequest request,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<AuthResult> SignInAsync(
            SignInRequest request,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<bool> RevokeSessionAsync(
            string? sessionId,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class FakeMcpToolService : IMcpToolService
    {
        public int AttemptCount { get; private set; }
        public int ProfileCallCount { get; private set; }

        public Task<Result> RegisterAttemptAsync(Guid runId, CancellationToken cancellationToken)
        {
            AttemptCount++;
            return Task.FromResult(Result.Success());
        }

        public Task<Result<McpProfileResult>> GetProfileAsync(
            Guid runId,
            string member,
            CancellationToken cancellationToken)
        {
            ProfileCallCount++;
            return Task.FromResult(Result.Success(new McpProfileResult(
                [new McpProfileMember("traveler-1", [], [])])));
        }

        public Task<Result<McpPlaceSearchResult>> SearchPlacesAsync(
            Guid runId, McpPlaceSearchRequest request, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<Result<McpMenuResult>> GetMenuAsync(
            Guid runId, string place, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<Result<McpTravelResult>> GetTravelTimeAsync(
            Guid runId, McpTravelRequest request, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<Result<McpWeatherResult>> GetWeatherAsync(
            Guid runId, McpWeatherRequest request, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<Result<McpCostResult>> ComputeCostAsync(
            Guid runId, IReadOnlyList<McpScheduleDay> days, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<Result<McpValidationResult>> ValidatePlanAsync(
            Guid runId, IReadOnlyList<McpScheduleDay> days, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
