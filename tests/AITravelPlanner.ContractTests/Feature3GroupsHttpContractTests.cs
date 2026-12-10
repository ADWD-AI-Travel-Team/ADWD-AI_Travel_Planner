using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AITravelPlanner.Application.Auth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AITravelPlanner.ContractTests;

public sealed class Feature3GroupsHttpContractTests
{
    private const string UnauthenticatedType =
        "https://ai-travel.example/problems/unauthenticated";
    private const string ValidationType =
        "https://ai-travel.example/problems/validation";
    private const string NotFoundType =
        "https://ai-travel.example/problems/not-found";
    private const string CsrfType =
        "https://ai-travel.example/problems/csrf";
    private const string PreviewPath = "/group-invitations/preview";
    private const string ValidButUnknownToken =
        "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";
    private const string SessionId = "valid-session";

    [Theory]
    [InlineData("POST", "/groups", "{\"name\":\"Crew\",\"totalBudgetVnd\":0}")]
    [InlineData("GET", "/groups", null)]
    [InlineData("GET", "/groups/c0a80101-0000-4000-8000-000000000001", null)]
    [InlineData(
        "PUT",
        "/groups/c0a80101-0000-4000-8000-000000000001/budget",
        "{\"totalBudgetVnd\":0,\"expectedRevision\":1}")]
    [InlineData(
        "PUT",
        "/groups/c0a80101-0000-4000-8000-000000000001/members/me/cap",
        "{\"capVnd\":0,\"expectedRevision\":1}")]
    [InlineData(
        "POST",
        "/groups/c0a80101-0000-4000-8000-000000000001/invitations",
        "{}")]
    [InlineData(
        "DELETE",
        "/groups/c0a80101-0000-4000-8000-000000000001/invitations/current",
        null)]
    [InlineData(
        "POST",
        "/group-invitations/accept",
        "{\"token\":\"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA\"}")]
    [InlineData("GET", "/me/active-group", null)]
    [InlineData("PUT", "/me/active-group", "{\"groupId\":null}")]
    public async Task Protected_routes_require_an_authenticated_session(
        string method,
        string path,
        string? jsonBody)
    {
        await using var host = new Feature3TestHost();
        using var client = host.CreateHttpsClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (jsonBody is not null)
        {
            request.Content = new StringContent(
                jsonBody,
                Encoding.UTF8,
                "application/json");
        }

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(
            response,
            HttpStatusCode.Unauthorized,
            UnauthenticatedType,
            "authentication-required",
            path);
    }

    [Theory]
    [InlineData("POST", "/groups", "{\"name\":\"Crew\",\"totalBudgetVnd\":0}")]
    [InlineData(
        "PUT",
        "/groups/c0a80101-0000-4000-8000-000000000001/budget",
        "{\"totalBudgetVnd\":0,\"expectedRevision\":1}")]
    [InlineData(
        "PUT",
        "/groups/c0a80101-0000-4000-8000-000000000001/members/me/cap",
        "{\"capVnd\":0,\"expectedRevision\":1}")]
    [InlineData(
        "POST",
        "/groups/c0a80101-0000-4000-8000-000000000001/invitations",
        "{}")]
    [InlineData(
        "DELETE",
        "/groups/c0a80101-0000-4000-8000-000000000001/invitations/current",
        null)]
    [InlineData(
        "POST",
        "/group-invitations/accept",
        "{\"token\":\"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA\"}")]
    [InlineData("PUT", "/me/active-group", "{\"groupId\":null}")]
    public async Task Mutations_require_csrf_after_authentication(
        string method,
        string path,
        string? jsonBody)
    {
        await using var host = new Feature3TestHost();
        using var client = host.CreateHttpsClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        request.Headers.Add("Cookie", $"session_id={SessionId}");
        if (jsonBody is not null)
        {
            request.Content = new StringContent(
                jsonBody,
                Encoding.UTF8,
                "application/json");
        }

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(
            response,
            HttpStatusCode.Forbidden,
            CsrfType,
            "security-validation-failed",
            path);
    }

    [Fact]
    public async Task Mutation_rejects_an_invalid_csrf_token()
    {
        await using var host = new Feature3TestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);
        using var request = new HttpRequestMessage(HttpMethod.Put, "/me/active-group")
        {
            Content = JsonContent.Create(new { groupId = (string?)null })
        };
        request.Headers.Add("Cookie", $"{csrf.Cookie}; session_id={SessionId}");
        request.Headers.Add("X-CSRF-TOKEN", "invalid-token");

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(
            response,
            HttpStatusCode.Forbidden,
            CsrfType,
            "security-validation-failed",
            "/me/active-group");
    }

    [Fact]
    public async Task Mutation_rejects_a_disallowed_origin()
    {
        await using var host = new Feature3TestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);
        using var request = new HttpRequestMessage(HttpMethod.Put, "/me/active-group")
        {
            Content = JsonContent.Create(new { groupId = (string?)null })
        };
        request.Headers.Add("Cookie", $"{csrf.Cookie}; session_id={SessionId}");
        request.Headers.Add("X-CSRF-TOKEN", csrf.Token);
        request.Headers.Add("Origin", "https://evil.example");

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(
            response,
            HttpStatusCode.Forbidden,
            CsrfType,
            "security-validation-failed",
            "/me/active-group");
    }

    [Fact]
    public async Task Preview_is_public_and_unknown_valid_token_is_nondisclosing()
    {
        await using var host = new Feature3TestHost();
        using var client = host.CreateHttpsClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, PreviewPath)
        {
            Content = JsonContent.Create(new { token = ValidButUnknownToken })
        };

        using var response = await client.SendAsync(request);
        var responseBody = await response.Content.ReadAsStringAsync();

        await AssertProblemAsync(
            response,
            HttpStatusCode.NotFound,
            NotFoundType,
            "invitation-unavailable",
            PreviewPath);
        Assert.DoesNotContain(ValidButUnknownToken, responseBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Preview_rejects_invalid_token_format()
    {
        await using var host = new Feature3TestHost();
        using var client = host.CreateHttpsClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, PreviewPath)
        {
            Content = JsonContent.Create(new { token = "not-a-token" })
        };

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(
            response,
            HttpStatusCode.UnprocessableEntity,
            ValidationType,
            "invalid-token-format",
            PreviewPath);
    }

    [Fact]
    public async Task Preview_rejects_malformed_json()
    {
        await using var host = new Feature3TestHost();
        using var client = host.CreateHttpsClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, PreviewPath)
        {
            Content = new StringContent("{", Encoding.UTF8, "application/json")
        };

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            ValidationType,
            "invalid-json",
            PreviewPath);
    }

    [Fact]
    public async Task Preview_rejects_unknown_body_properties()
    {
        await using var host = new Feature3TestHost();
        using var client = host.CreateHttpsClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, PreviewPath)
        {
            Content = JsonContent.Create(new
            {
                token = ValidButUnknownToken,
                accountId = "caller-supplied"
            })
        };

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            ValidationType,
            "unknown-property",
            PreviewPath);
    }

    [Fact]
    public async Task Preview_rejects_unknown_query_parameters()
    {
        await using var host = new Feature3TestHost();
        using var client = host.CreateHttpsClient();
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"{PreviewPath}?unexpected=true")
        {
            Content = JsonContent.Create(new { token = ValidButUnknownToken })
        };

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            ValidationType,
            "unknown-query",
            PreviewPath);
    }

    private static async Task AssertProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedType,
        string expectedCode,
        string expectedInstance)
    {
        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal(
            "application/problem+json",
            response.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var problem = document.RootElement;
        Assert.Equal(expectedType, problem.GetProperty("type").GetString());
        Assert.Equal((int)expectedStatus, problem.GetProperty("status").GetInt32());
        Assert.Equal(expectedInstance, problem.GetProperty("instance").GetString());
        Assert.Equal(expectedCode, problem.GetProperty("code").GetString());
        Assert.True(problem.TryGetProperty("title", out _));
        Assert.True(problem.TryGetProperty("detail", out _));
    }

    private static async Task<(string Token, string Cookie)> GetCsrfAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/auth/csrf");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var token = document.RootElement.GetProperty("requestToken").GetString()
            ?? throw new InvalidOperationException("Missing CSRF token.");
        var cookie = string.Join(
            "; ",
            response.Headers.GetValues("Set-Cookie")
                .Select(value => value.Split(';', 2)[0]));
        return (token, cookie);
    }

    private sealed class Feature3TestHost : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, configuration) =>
            {
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Auth:FrontendOrigin"] = "https://frontend.example",
                    ["ConnectionStrings:DefaultConnection"] =
                        "Host=127.0.0.1;Database=feature3_contract_tests;Username=test;Password=test"
                });
            });
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IAuthService>();
                services.AddSingleton<IAuthService, TestAuthService>();
            });
        }

        public HttpClient CreateHttpsClient() => CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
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
}
