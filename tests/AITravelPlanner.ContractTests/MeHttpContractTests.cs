using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Shared;
using AITravelPlanner.Application.Abstractions.Repositories;
using AITravelPlanner.Application.Auth;
using AITravelPlanner.Application.DTOs;
using AITravelPlanner.Application.Me;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AITravelPlanner.ContractTests;

public sealed class MeHttpContractTests
{
    private static readonly Guid AccountId =
        Guid.Parse("11111111-1111-1111-1111-111111111111");
    private const string SessionId = "test-session";
    private const string ValidationType = "https://ai-travel.example/problems/validation";
    private static readonly string[] ProfileInterests = ["coffee", "history"];
    private static readonly string[] RequestedInterests = ["  Coffee ", "History  "];
    private static readonly string[] ReplacedInterests = ["Coffee", "History"];
    private static readonly string[] DuplicateInterests = [" Coffee ", "coffee"];

    [Fact]
    public async Task Get_profile_returns_only_the_authenticated_members_profile()
    {
        await using var host = new MeTestHost();
        using var client = host.CreateHttpsClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/me/profile");
        request.Headers.Add("Cookie", $"session_id={SessionId}");

        using var response = await client.SendAsync(request);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal(AccountId, host.Repository.LastAccountId);
        Assert.Equal("Member", body.RootElement.GetProperty("displayName").GetString());
        Assert.Equal(
            ProfileInterests,
            body.RootElement.GetProperty("interests").EnumerateArray()
                .Select(item => item.GetString()).ToArray());
    }

    [Fact]
    public async Task Missing_or_invalid_session_returns_401_problem()
    {
        await using var host = new MeTestHost();
        using var client = host.CreateHttpsClient();

        using var response = await client.GetAsync("/me/profile");

        await AssertProblemAsync(
            response,
            HttpStatusCode.Unauthorized,
            "https://ai-travel.example/problems/unauthenticated");
        Assert.Equal(0, host.Repository.Reads);
    }

    [Fact]
    public async Task Replace_interests_trims_values_and_returns_the_replaced_profile()
    {
        await using var host = new MeTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);
        using var request = CreateMutation(
            HttpMethod.Put,
            "/me/profile/interests",
            csrf,
            new { interests = RequestedInterests });

        using var response = await client.SendAsync(request);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal(ReplacedInterests, host.Repository.SavedInterests);
        Assert.Equal(ReplacedInterests,
            body.RootElement.GetProperty("interests").EnumerateArray()
                .Select(item => item.GetString()).ToArray());
    }

    [Fact]
    public async Task Invalid_duplicate_interests_return_422_without_changing_the_list()
    {
        await using var host = new MeTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);
        using var request = CreateMutation(
            HttpMethod.Put,
            "/me/profile/interests",
            csrf,
            new { interests = DuplicateInterests });

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, ValidationType);
        Assert.Equal(0, host.Repository.InterestUpdates);
    }

    [Fact]
    public async Task Empty_interest_list_clears_the_members_interests()
    {
        await using var host = new MeTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);
        using var request = CreateMutation(
            HttpMethod.Put,
            "/me/profile/interests",
            csrf,
            new { interests = Array.Empty<string>() });

        using var response = await client.SendAsync(request);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(host.Repository.SavedInterests);
        Assert.Empty(body.RootElement.GetProperty("interests").EnumerateArray());
    }

    [Fact]
    public async Task More_than_twenty_interests_returns_422_without_saving()
    {
        await using var host = new MeTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);
        using var request = CreateMutation(
            HttpMethod.Put,
            "/me/profile/interests",
            csrf,
            new { interests = Enumerable.Range(1, 21).Select(index => $"interest-{index}").ToArray() });

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, ValidationType);
        Assert.Equal(0, host.Repository.InterestUpdates);
    }

    [Fact]
    public async Task Missing_interests_returns_422_and_unknown_request_fields_return_400()
    {
        await using var host = new MeTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);
        using var missingInterests = CreateMutation(
            HttpMethod.Put,
            "/me/profile/interests",
            csrf,
            new { });

        using var missingResponse = await client.SendAsync(missingInterests);
        await AssertProblemAsync(
            missingResponse,
            HttpStatusCode.UnprocessableEntity,
            ValidationType);

        using var unknownField = CreateMutation(
            HttpMethod.Put,
            "/me/profile/interests",
            csrf,
            new { interests = Array.Empty<string>(), accountId = AccountId });
        using var unknownResponse = await client.SendAsync(unknownField);

        await AssertProblemAsync(
            unknownResponse,
            HttpStatusCode.BadRequest,
            ValidationType);
        Assert.Equal(0, host.Repository.InterestUpdates);
    }

    [Fact]
    public async Task Add_want_to_go_returns_201_and_place_details()
    {
        await using var host = new MeTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);
        using var request = CreateMutation(
            HttpMethod.Post,
            "/me/want-to-go",
            csrf,
            new { placeId = "place-123" });

        using var response = await client.SendAsync(request);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("/me/want-to-go/place-123", response.Headers.Location?.OriginalString);
        Assert.Equal("place-123", body.RootElement.GetProperty("placeId").GetString());
        Assert.Equal("Place name", body.RootElement.GetProperty("name").GetString());
        Assert.Equal(AccountId, host.Repository.LastAccountId);
    }

    [Theory]
    [InlineData("existing", HttpStatusCode.Conflict, "https://ai-travel.example/problems/conflict")]
    [InlineData("missing", HttpStatusCode.NotFound, "https://ai-travel.example/problems/not-found")]
    [InlineData("bad id", HttpStatusCode.BadRequest, ValidationType)]
    [InlineData(null, HttpStatusCode.BadRequest, ValidationType)]
    public async Task Add_want_to_go_maps_conflict_not_found_and_malformed_ids(
        string? placeId,
        HttpStatusCode status,
        string type)
    {
        await using var host = new MeTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);
        using var request = CreateMutation(
            HttpMethod.Post,
            "/me/want-to-go",
            csrf,
            new { placeId });

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(response, status, type);
    }

    [Fact]
    public async Task Get_want_to_go_returns_paged_items_and_forwards_page_and_page_size()
    {
        await using var host = new MeTestHost();
        using var client = host.CreateHttpsClient();
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            "/me/want-to-go?page=2&pageSize=5");
        request.Headers.Add("Cookie", $"session_id={SessionId}");

        using var response = await client.SendAsync(request);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, host.Repository.LastPageNumber);
        Assert.Equal(5, host.Repository.LastPageSize);
        Assert.Equal(2, body.RootElement.GetProperty("pageNumber").GetInt32());
        Assert.Equal(5, body.RootElement.GetProperty("pageSize").GetInt32());
        Assert.Equal(11, body.RootElement.GetProperty("totalCount").GetInt32());
        Assert.Equal(3, body.RootElement.GetProperty("totalPages").GetInt32());
        Assert.True(body.RootElement.GetProperty("hasNextPage").GetBoolean());
        Assert.True(body.RootElement.GetProperty("hasPreviousPage").GetBoolean());
        Assert.Single(body.RootElement.GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task Get_want_to_go_uses_default_page_and_page_size()
    {
        await using var host = new MeTestHost();
        using var client = host.CreateHttpsClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/me/want-to-go");
        request.Headers.Add("Cookie", $"session_id={SessionId}");

        using var response = await client.SendAsync(request);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, host.Repository.LastPageNumber);
        Assert.Equal(20, host.Repository.LastPageSize);
        Assert.Equal(1, body.RootElement.GetProperty("pageNumber").GetInt32());
        Assert.Equal(20, body.RootElement.GetProperty("pageSize").GetInt32());
    }

    [Theory]
    [InlineData("?page=0")]
    [InlineData("?page=-1")]
    [InlineData("?page=one")]
    [InlineData("?page=2147483648")]
    [InlineData("?pageSize=0")]
    [InlineData("?pageSize=51")]
    [InlineData("?pageSize=one")]
    [InlineData("?cursor=legacy")]
    [InlineData("?other=1")]
    [InlineData("?page=1&page=2")]
    public async Task Invalid_want_to_go_pagination_returns_400(string query)
    {
        await using var host = new MeTestHost();
        using var client = host.CreateHttpsClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/me/want-to-go" + query);
        request.Headers.Add("Cookie", $"session_id={SessionId}");

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            "https://ai-travel.example/problems/invalid-pagination");
        Assert.Equal(0, host.Repository.PageReads);
    }

    [Fact]
    public async Task Remove_want_to_go_returns_204_and_missing_entry_returns_404()
    {
        await using var host = new MeTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);
        using var request = CreateMutation(
            HttpMethod.Delete,
            "/me/want-to-go/place-123",
            csrf);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal(AccountId, host.Repository.LastAccountId);

        using var missingRequest = CreateMutation(
            HttpMethod.Delete,
            "/me/want-to-go/missing",
            csrf);
        using var missingResponse = await client.SendAsync(missingRequest);
        await AssertProblemAsync(
            missingResponse,
            HttpStatusCode.NotFound,
            "https://ai-travel.example/problems/not-found");
    }

    [Fact]
    public async Task State_change_without_valid_csrf_returns_403()
    {
        await using var host = new MeTestHost();
        using var client = host.CreateHttpsClient();
        using var request = new HttpRequestMessage(HttpMethod.Delete, "/me/want-to-go/place-123");
        request.Headers.Add("Cookie", $"session_id={SessionId}");

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(
            response,
            HttpStatusCode.Forbidden,
            "https://ai-travel.example/problems/csrf");
        Assert.Equal(0, host.Repository.Removals);
    }

    [Fact]
    public async Task State_change_from_disallowed_origin_returns_403()
    {
        await using var host = new MeTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);
        using var request = CreateMutation(
            HttpMethod.Delete,
            "/me/want-to-go/place-123",
            csrf);
        request.Headers.Remove("Origin");
        request.Headers.Add("Origin", "https://not-allowed.example");

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(
            response,
            HttpStatusCode.Forbidden,
            "https://ai-travel.example/problems/csrf");
        Assert.Equal(0, host.Repository.Removals);
    }

    [Fact]
    public async Task Unexpected_repository_failure_returns_safe_500_problem()
    {
        await using var host = new MeTestHost();
        host.Repository.ThrowOnRead = true;
        using var client = host.CreateHttpsClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/me/profile");
        request.Headers.Add("Cookie", $"session_id={SessionId}");

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(
            response,
            HttpStatusCode.InternalServerError,
            "https://ai-travel.example/problems/internal");
    }

    private static HttpRequestMessage CreateMutation(
        HttpMethod method,
        string path,
        (string Token, string Cookie) csrf,
        object? body = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        request.Headers.Add("X-CSRF-TOKEN", csrf.Token);
        request.Headers.Add("Cookie", $"{csrf.Cookie}; session_id={SessionId}");
        request.Headers.Add("Origin", "https://frontend.example");
        return request;
    }

    private static async Task<(string Token, string Cookie)> GetCsrfAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/auth/csrf");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var token = body.RootElement.GetProperty("requestToken").GetString()
            ?? throw new InvalidOperationException("Missing request token.");
        var cookie = string.Join("; ",
            response.Headers.GetValues("Set-Cookie")
                .Select(value => value.Split(';', 2)[0]));
        return (token, cookie);
    }

    private static async Task AssertProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode status,
        string type)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(type, body.RootElement.GetProperty("type").GetString());
        Assert.Equal((int)status, body.RootElement.GetProperty("status").GetInt32());
        Assert.True(body.RootElement.TryGetProperty("instance", out _));
    }

    private sealed class MeTestHost : WebApplicationFactory<Program>
    {
        public FakeMemberProfileRepository Repository { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, configuration) =>
            {
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Auth:FrontendOrigin"] = "https://frontend.example"
                });
            });
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IAuthService>();
                services.AddSingleton<IAuthService, FakeAuthService>();
                services.RemoveAll<IMemberProfileRepository>();
                services.AddSingleton<IMemberProfileRepository>(Repository);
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
        public Task<Guid?> GetAccountIdForSessionAsync(
            string? sessionId,
            CancellationToken cancellationToken)
            => Task.FromResult<Guid?>(
                sessionId == SessionId ? AccountId : null);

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

    private sealed class FakeMemberProfileRepository : IMemberProfileRepository
    {
        private static readonly DateTimeOffset SavedAt =
            new(2026, 12, 3, 10, 30, 0, TimeSpan.Zero);
        private static readonly WantToGoEntryDto Entry =
            new("place-123", "Place name", "q1", "cafe", SavedAt);

        public int Reads { get; private set; }
        public int InterestUpdates { get; private set; }
        public int PageReads { get; private set; }
        public int Removals { get; private set; }
        public bool ThrowOnRead { get; set; }
        public Guid? LastAccountId { get; private set; }
        public int LastPageNumber { get; private set; }
        public int LastPageSize { get; private set; }
        public string[] SavedInterests { get; private set; } = [];

        public Task<MemberProfileDto?> GetProfileAsync(
            Guid accountId,
            CancellationToken cancellationToken)
        {
            Reads++;
            LastAccountId = accountId;
            if (ThrowOnRead)
                throw new InvalidOperationException("Database failure.");
            return Task.FromResult<MemberProfileDto?>(
                new MemberProfileDto("Member", ["coffee", "history"]));
        }

        public Task<MemberProfileDto?> ReplaceInterestsAsync(
            Guid accountId,
            IReadOnlyList<string> interests,
            CancellationToken cancellationToken)
        {
            InterestUpdates++;
            LastAccountId = accountId;
            SavedInterests = interests.ToArray();
            return Task.FromResult<MemberProfileDto?>(
                new MemberProfileDto("Member", SavedInterests));
        }

        public Task<AddWantToGoResult> AddWantToGoAsync(
            Guid accountId,
            string placeId,
            CancellationToken cancellationToken)
        {
            LastAccountId = accountId;
            var result = placeId switch
            {
                "missing" => new AddWantToGoResult(AddWantToGoStatus.PlaceNotFound, null),
                "existing" => new AddWantToGoResult(AddWantToGoStatus.AlreadyExists, null),
                _ => new AddWantToGoResult(AddWantToGoStatus.Created, Entry with { PlaceId = placeId })
            };
            return Task.FromResult(result);
        }

        public Task<PagedList<WantToGoEntryDto>> GetWantToGoAsync(
            Guid accountId,
            int pageNumber,
            int pageSize,
            CancellationToken cancellationToken)
        {
            PageReads++;
            LastAccountId = accountId;
            LastPageNumber = pageNumber;
            LastPageSize = pageSize;
            return Task.FromResult(
                new PagedList<WantToGoEntryDto>([Entry], pageNumber, pageSize, totalCount: 11));
        }

        public Task<bool> RemoveWantToGoAsync(
            Guid accountId,
            string placeId,
            CancellationToken cancellationToken)
        {
            Removals++;
            LastAccountId = accountId;
            return Task.FromResult(placeId != "missing");
        }
    }
}
