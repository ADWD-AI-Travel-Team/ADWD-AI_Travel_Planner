using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AITravelPlanner.Application.Auth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AITravelPlanner.ContractTests;

public sealed class AuthHttpContractTests
{
    [Fact]
    public async Task Csrf_returns_short_lived_request_token()
    {
        await using var host = new AuthTestHost();
        using var client = host.CreateHttpsClient();

        var response = await client.GetAsync("/auth/csrf");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.False(string.IsNullOrWhiteSpace(document.RootElement.GetProperty("requestToken").GetString()));
    }

    [Fact]
    public async Task Registration_returns_201_session_cookie_and_account()
    {
        await using var host = new AuthTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);
        using var request = JsonRequest(HttpMethod.Post, "/auth/accounts", new
        {
            displayName = "Member",
            email = "Member@example.com",
            password = "A-strong-example-password1"
        });
        request.Headers.Add("X-CSRF-TOKEN", csrf.Token);
        request.Headers.Add("Cookie", csrf.Cookie);
        request.Headers.Add("Origin", "https://frontend.example");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var setCookie = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        Assert.Contains("session_id=", setCookie);
        Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=none", setCookie, StringComparison.OrdinalIgnoreCase);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("member@example.com", document.RootElement.GetProperty("email").GetString());
        Assert.Equal("Member", document.RootElement.GetProperty("displayName").GetString());
        Assert.False(document.RootElement.TryGetProperty("password", out _));
    }

    [Fact]
    public async Task Registration_duplicate_email_returns_409()
    {
        await using var host = new AuthTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);
        using var request = JsonRequest(HttpMethod.Post, "/auth/accounts", new
        {
            displayName = "Member",
            email = "duplicate@example.com",
            password = "A-strong-example-password1"
        });
        request.Headers.Add("X-CSRF-TOKEN", csrf.Token);
        request.Headers.Add("Cookie", csrf.Cookie);
        request.Headers.Add("Origin", "https://frontend.example");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await AssertProblemAsync(
            response,
            "https://ai-travel.example/problems/conflict",
            409);
    }

    [Fact]
    public async Task Sign_in_returns_200_no_body_and_session_cookie()
    {
        await using var host = new AuthTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);
        using var request = JsonRequest(HttpMethod.Post, "/auth/sessions", new
        {
            email = "Member@example.com",
            password = "A-strong-example-password1"
        });
        request.Headers.Add("X-CSRF-TOKEN", csrf.Token);
        request.Headers.Add("Cookie", csrf.Cookie);
        request.Headers.Add("Origin", "https://frontend.example");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(string.Empty, await response.Content.ReadAsStringAsync());
        var setCookie = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        Assert.Contains("session_id=", setCookie);
        Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Sign_in_unknown_email_and_wrong_password_are_neutral_401()
    {
        await using var host = new AuthTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);

        using var unknownRequest = JsonRequest(HttpMethod.Post, "/auth/sessions", new
        {
            email = "missing@example.com",
            password = "A-strong-example-password1"
        });
        unknownRequest.Headers.Add("X-CSRF-TOKEN", csrf.Token);
        unknownRequest.Headers.Add("Cookie", csrf.Cookie);
        unknownRequest.Headers.Add("Origin", "https://frontend.example");
        var unknownResponse = await client.SendAsync(unknownRequest);

        using var wrongPasswordRequest = JsonRequest(HttpMethod.Post, "/auth/sessions", new
        {
            email = "member@example.com",
            password = "Wrong-password-123"
        });
        wrongPasswordRequest.Headers.Add("X-CSRF-TOKEN", csrf.Token);
        wrongPasswordRequest.Headers.Add("Cookie", csrf.Cookie);
        wrongPasswordRequest.Headers.Add("Origin", "https://frontend.example");
        var wrongPasswordResponse = await client.SendAsync(wrongPasswordRequest);

        Assert.Equal(HttpStatusCode.Unauthorized, unknownResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongPasswordResponse.StatusCode);
        await AssertProblemAsync(
            unknownResponse,
            "https://ai-travel.example/problems/invalid-credentials",
            401);
        await AssertProblemAsync(
            wrongPasswordResponse,
            "https://ai-travel.example/problems/invalid-credentials",
            401);
    }

    [Fact]
    public async Task Sign_out_returns_204_and_clears_database_session_cookie()
    {
        await using var host = new AuthTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);
        using var request = new HttpRequestMessage(HttpMethod.Delete, "/auth/session");
        request.Headers.Add("X-CSRF-TOKEN", csrf.Token);
        request.Headers.Add("Cookie",
            $"{csrf.Cookie}; session_id=00112233445566778899aabbccddeeff");
        request.Headers.Add("Origin", "https://frontend.example");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var setCookie = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        Assert.Contains("session_id=", setCookie);
        Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "00112233445566778899aabbccddeeff",
            host.AuthService.RevokedSessionIds);
    }

    [Fact]
    public async Task Missing_or_invalid_csrf_returns_403()
    {
        await using var host = new AuthTestHost();
        using var client = host.CreateHttpsClient();
        using var request = JsonRequest(HttpMethod.Post, "/auth/accounts", new
        {
            displayName = "Member",
            email = "member@example.com",
            password = "A-strong-example-password"
        });
        request.Headers.Add("Origin", "https://frontend.example");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await AssertProblemAsync(
            response,
            "https://ai-travel.example/problems/csrf",
            403);
    }

    [Fact]
    public async Task Disallowed_origin_returns_403()
    {
        await using var host = new AuthTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);
        using var request = JsonRequest(HttpMethod.Post, "/auth/sessions", new
        {
            email = "member@example.com",
            password = "A-strong-example-password"
        });
        request.Headers.Add("X-CSRF-TOKEN", csrf.Token);
        request.Headers.Add("Cookie", csrf.Cookie);
        request.Headers.Add("Origin", "https://evil.example");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await AssertProblemAsync(
            response,
            "https://ai-travel.example/problems/csrf",
            403);
    }

    [Fact]
    public async Task Malformed_and_unknown_json_return_400()
    {
        await using var host = new AuthTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);

        using var malformedRequest = new HttpRequestMessage(HttpMethod.Post, "/auth/accounts")
        {
            Content = new StringContent("{", System.Text.Encoding.UTF8, "application/json")
        };
        malformedRequest.Headers.Add("X-CSRF-TOKEN", csrf.Token);
        malformedRequest.Headers.Add("Cookie", csrf.Cookie);
        malformedRequest.Headers.Add("Origin", "https://frontend.example");
        var malformedResponse = await client.SendAsync(malformedRequest);

        using var unknownRequest = JsonRequest(HttpMethod.Post, "/auth/accounts", new
        {
            displayName = "Member",
            email = "member@example.com",
            password = "A-strong-example-password",
            userId = "caller-supplied"
        });
        unknownRequest.Headers.Add("X-CSRF-TOKEN", csrf.Token);
        unknownRequest.Headers.Add("Cookie", csrf.Cookie);
        unknownRequest.Headers.Add("Origin", "https://frontend.example");
        var unknownResponse = await client.SendAsync(unknownRequest);

        Assert.Equal(HttpStatusCode.BadRequest, malformedResponse.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknownResponse.StatusCode);
    }

    [Fact]
    public async Task Invalid_registration_and_sign_in_shapes_return_422()
    {
        await using var host = new AuthTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);

        using var registrationRequest = JsonRequest(HttpMethod.Post, "/auth/accounts", new
        {
            displayName = "",
            email = "bad",
            password = "short"
        });
        registrationRequest.Headers.Add("X-CSRF-TOKEN", csrf.Token);
        registrationRequest.Headers.Add("Cookie", csrf.Cookie);
        registrationRequest.Headers.Add("Origin", "https://frontend.example");
        var registrationResponse = await client.SendAsync(registrationRequest);

        using var signInRequest = JsonRequest(HttpMethod.Post, "/auth/sessions", new
        {
            email = "bad",
            password = "short"
        });
        signInRequest.Headers.Add("X-CSRF-TOKEN", csrf.Token);
        signInRequest.Headers.Add("Cookie", csrf.Cookie);
        signInRequest.Headers.Add("Origin", "https://frontend.example");
        var signInResponse = await client.SendAsync(signInRequest);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, registrationResponse.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, signInResponse.StatusCode);
    }

    private static HttpRequestMessage JsonRequest(
        HttpMethod method,
        string path,
        object body)
        => new(method, path) { Content = JsonContent.Create(body) };

    private static async Task<(string Token, string Cookie)> GetCsrfAsync(HttpClient client)
    {
        var response = await client.GetAsync("/auth/csrf");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var token = document.RootElement.GetProperty("requestToken").GetString()
            ?? throw new InvalidOperationException("Missing CSRF token.");
        var cookie = string.Join("; ",
            response.Headers.GetValues("Set-Cookie")
                .Select(value => value.Split(';', 2)[0]));
        return (token, cookie);
    }

    private static async Task AssertProblemAsync(
        HttpResponseMessage response,
        string type,
        int status)
    {
        Assert.Equal("application/problem+json",
            response.Content.Headers.ContentType?.MediaType);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(type, document.RootElement.GetProperty("type").GetString());
        Assert.Equal(status, document.RootElement.GetProperty("status").GetInt32());
        Assert.True(document.RootElement.TryGetProperty("instance", out _));
    }

    private sealed class AuthTestHost : WebApplicationFactory<Program>
    {
        public FakeAuthService AuthService { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, configuration) =>
            {
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Auth:FrontendOrigin"] = "https://frontend.example",
                    ["Auth:SessionLifetimeMinutes"] = "60"
                });
            });
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IAuthService>();
                services.AddSingleton<IAuthService>(AuthService);
                services.RemoveAll<IAuthAttemptLimiter>();
                services.AddSingleton<IAuthAttemptLimiter, AllowAllAttempts>();
            });
        }

        public HttpClient CreateHttpsClient() => CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });
    }

    private sealed class FakeAuthService : IAuthService
    {
        public HashSet<string> RevokedSessionIds { get; } =
            new(StringComparer.Ordinal);

        public Task<AuthResult> RegisterAsync(
            CreateAccountRequest request,
            CancellationToken cancellationToken)
        {
            var email = request.Email.Trim().ToLowerInvariant();
            if (email == "duplicate@example.com")
                return Task.FromResult(new AuthResult(null, AuthFailure.Conflict));

            var session = new AuthSessionResponse(
                "11111111-1111-1111-1111-111111111111",
                request.DisplayName.Trim(),
                email,
                DateTimeOffset.UtcNow.AddHours(1));
            return Task.FromResult(new AuthResult(
                session,
                AuthFailure.None,
                "00112233445566778899aabbccddeeff"));
        }

        public Task<AuthResult> SignInAsync(
            SignInRequest request,
            CancellationToken cancellationToken)
        {
            var email = request.Email.Trim().ToLowerInvariant();
            if (email == "missing@example.com"
                || request.Password == "Wrong-password-123")
            {
                return Task.FromResult(
                    new AuthResult(null, AuthFailure.InvalidCredentials));
            }

            var session = new AuthSessionResponse(
                "11111111-1111-1111-1111-111111111111",
                "Member",
                email,
                DateTimeOffset.UtcNow.AddHours(1));
            return Task.FromResult(new AuthResult(
                session,
                AuthFailure.None,
                "00112233445566778899aabbccddeeff"));
        }

        public Task<bool> RevokeSessionAsync(
            string? sessionId,
            CancellationToken cancellationToken)
        {
            if (sessionId is not null)
                RevokedSessionIds.Add(sessionId);
            return Task.FromResult(true);
        }

        public Task<Guid?> GetAccountIdForSessionAsync(
            string? sessionId,
            CancellationToken cancellationToken)
            => Task.FromResult<Guid?>(
                sessionId == "00112233445566778899aabbccddeeff"
                    ? Guid.Parse("11111111-1111-1111-1111-111111111111")
                    : null);
    }

    private sealed class AllowAllAttempts : IAuthAttemptLimiter
    {
        public bool TryPermit(string ipAddress, string normalizedEmail) => true;
    }
}
