using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Shared;
using AITravelPlanner.Application.Abstractions.Repositories;
using AITravelPlanner.Application.Auth;
using AITravelPlanner.Application.DTOs;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AITravelPlanner.ContractTests;

public sealed class PlaceHttpContractTests
{
    private static readonly Guid AccountId =
        Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly DateTimeOffset CheckedInAt =
        new(2026, 12, 3, 4, 30, 0, TimeSpan.Zero);
    private static readonly DateTime ReviewCreatedAt =
        new(2026, 12, 3, 4, 35, 0, DateTimeKind.Utc);
    private const string SessionId = "test-session";
    private const string ValidationType = "https://ai-travel.example/problems/validation";
    private const string InvalidPaginationType =
        "https://ai-travel.example/problems/invalid-pagination";
    private const string CsrfType = "https://ai-travel.example/problems/csrf";
    private static readonly CheckInDto CheckIn =
        new("opaque-check-in-id", "place-123", CheckedInAt);
    private static readonly ReviewDto Review =
        new("place-123", 5, ReviewCreatedAt, ReviewCreatedAt);

    [Fact]
    public async Task Check_in_creates_once_and_returns_existing_check_in_on_retry()
    {
        await using var host = new PlaceTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);

        using var createRequest = CreateMutation(
            HttpMethod.Post,
            "/place/check-ins",
            csrf,
            new { placeId = "place-123" });
        using var created = await client.SendAsync(createRequest);
        using var createdBody = JsonDocument.Parse(await created.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal("no-store", created.Headers.CacheControl?.ToString());
        Assert.Equal("opaque-check-in-id", createdBody.RootElement.GetProperty("id").GetString());
        Assert.Equal("place-123", createdBody.RootElement.GetProperty("placeId").GetString());
        Assert.Equal(CheckedInAt, createdBody.RootElement.GetProperty("checkedInAt").GetDateTimeOffset());

        host.Repository.CheckInStatus = CheckInWriteStatus.AlreadyExists;
        using var retryRequest = CreateMutation(
            HttpMethod.Post,
            "/place/check-ins",
            csrf,
            new { placeId = "place-123" });
        using var retried = await client.SendAsync(retryRequest);
        using var retriedBody = JsonDocument.Parse(await retried.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, retried.StatusCode);
        Assert.Equal("opaque-check-in-id", retriedBody.RootElement.GetProperty("id").GetString());
        Assert.Equal(AccountId, host.Repository.LastAccountId);
        Assert.Equal(2, host.Repository.CheckInWrites);
    }

    [Fact]
    public async Task Malformed_place_id_returns_400_without_repository_access()
    {
        await using var host = new PlaceTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);
        using var request = CreateMutation(
            HttpMethod.Post,
            "/place/check-ins",
            csrf,
            new { placeId = "not a valid id" });

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, ValidationType);
        Assert.Equal(0, host.Repository.CheckInWrites);
    }

    [Fact]
    public async Task Visited_places_returns_paged_results_and_omits_missing_review()
    {
        await using var host = new PlaceTestHost();
        host.Repository.VisitedPage = new PagedList<VisitedPlaceDto>(
        [
            new VisitedPlaceDto(
                "place-123",
                "Place name",
                "q1",
                "cafe",
                10.7769m,
                106.7009m,
                CheckedInAt,
                CheckedInAt,
                null),
            new VisitedPlaceDto(
                "place-456",
                "Another place",
                "q3",
                "food",
                10.77m,
                106.69m,
                CheckedInAt,
                CheckedInAt.AddDays(1),
                new VisitedPlaceReviewDto(4, ReviewCreatedAt))
        ], 2, 5, 12);
        using var client = host.CreateHttpsClient();
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            "/place/visited-places?page=2&pageSize=5");
        request.Headers.Add("Cookie", $"session_id={SessionId}");

        using var response = await client.SendAsync(request);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = body.RootElement;
        var items = root.GetProperty("items").EnumerateArray().ToArray();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal(AccountId, host.Repository.LastAccountId);
        Assert.Equal(2, host.Repository.LastPageNumber);
        Assert.Equal(5, host.Repository.LastPageSize);
        Assert.Equal(12, root.GetProperty("totalCount").GetInt32());
        Assert.Equal(3, root.GetProperty("totalPages").GetInt32());
        Assert.True(root.GetProperty("hasNextPage").GetBoolean());
        Assert.True(root.GetProperty("hasPreviousPage").GetBoolean());
        Assert.False(items[0].TryGetProperty("review", out _));
        Assert.Equal(4, items[1].GetProperty("review").GetProperty("rating").GetInt32());
    }

    [Theory]
    [InlineData("?page=x")]
    [InlineData("?page=1&page=2")]
    [InlineData("?pageSize=51")]
    [InlineData("?cursor=legacy")]
    public async Task Invalid_visited_place_pagination_returns_400(string query)
    {
        await using var host = new PlaceTestHost();
        using var client = host.CreateHttpsClient();
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            "/place/visited-places" + query);
        request.Headers.Add("Cookie", $"session_id={SessionId}");

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, InvalidPaginationType);
        Assert.Equal(0, host.Repository.VisitedReads);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1.5)]
    [InlineData(6)]
    public async Task Invalid_review_rating_returns_422_without_repository_access(double rating)
    {
        await using var host = new PlaceTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);
        using var request = CreateMutation(
            HttpMethod.Put,
            "/place/reviews/place-123",
            csrf,
            new { rating });

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, ValidationType);
        Assert.Equal(0, host.Repository.ReviewWrites);
    }

    [Fact]
    public async Task Missing_review_rating_returns_422()
    {
        await using var host = new PlaceTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);
        using var request = CreateMutation(
            HttpMethod.Put,
            "/place/reviews/place-123",
            csrf,
            new { });

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, ValidationType);
        Assert.Equal(0, host.Repository.ReviewWrites);
    }

    [Fact]
    public async Task Review_requires_a_check_in_and_returns_create_status_for_new_reviews()
    {
        await using var host = new PlaceTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);
        host.Repository.ReviewResult =
            new ReviewWriteResult(ReviewWriteStatus.CheckInRequired, null);
        using var forbiddenRequest = CreateMutation(
            HttpMethod.Put,
            "/place/reviews/place-123",
            csrf,
            new { rating = 5 });

        using var forbidden = await client.SendAsync(forbiddenRequest);

        await AssertProblemAsync(
            forbidden,
            HttpStatusCode.Forbidden,
            "https://ai-travel.example/problems/forbidden");
        Assert.Equal(1, host.Repository.ReviewWrites);

        host.Repository.ReviewResult = new ReviewWriteResult(ReviewWriteStatus.Created, Review);
        using var createRequest = CreateMutation(
            HttpMethod.Put,
            "/place/reviews/place-123",
            csrf,
            new { rating = 5 });
        using var created = await client.SendAsync(createRequest);
        using var body = JsonDocument.Parse(await created.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal("place-123", body.RootElement.GetProperty("placeId").GetString());
        Assert.Equal(5, body.RootElement.GetProperty("rating").GetInt32());
        Assert.Equal(AccountId, host.Repository.LastAccountId);
        Assert.Equal(2, host.Repository.ReviewWrites);
    }

    [Fact]
    public async Task Mutations_without_csrf_are_rejected_before_repository_access()
    {
        await using var host = new PlaceTestHost();
        using var client = host.CreateHttpsClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/place/check-ins")
        {
            Content = JsonContent.Create(new { placeId = "place-123" })
        };
        request.Headers.Add("Cookie", $"session_id={SessionId}");

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, CsrfType);
        Assert.Equal(0, host.Repository.CheckInWrites);
    }

    [Fact]
    public async Task Missing_session_returns_401_before_visited_places_repository_access()
    {
        await using var host = new PlaceTestHost();
        using var client = host.CreateHttpsClient();

        using var response = await client.GetAsync("/place/visited-places");

        await AssertProblemAsync(
            response,
            HttpStatusCode.Unauthorized,
            "https://ai-travel.example/problems/unauthenticated");
        Assert.Equal(0, host.Repository.VisitedReads);
    }

    private static HttpRequestMessage CreateMutation(
        HttpMethod method,
        string path,
        (string Token, string Cookie) csrf,
        object body)
    {
        var request = new HttpRequestMessage(method, path)
        {
            Content = JsonContent.Create(body)
        };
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

    private sealed class PlaceTestHost : WebApplicationFactory<Program>
    {
        public FakePlaceRepository Repository { get; } = new();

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
                services.RemoveAll<IPlaceRepository>();
                services.AddSingleton<IPlaceRepository>(Repository);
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
            => Task.FromResult<Guid?>(sessionId == SessionId ? AccountId : null);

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

    private sealed class FakePlaceRepository : IPlaceRepository
    {
        public int CheckInWrites { get; private set; }
        public int ReviewWrites { get; private set; }
        public int VisitedReads { get; private set; }
        public Guid? LastAccountId { get; private set; }
        public int LastPageNumber { get; private set; }
        public int LastPageSize { get; private set; }
        public CheckInWriteStatus CheckInStatus { get; set; } = CheckInWriteStatus.Created;
        public ReviewWriteResult ReviewResult { get; set; } =
            new(ReviewWriteStatus.Created, Review);
        public PagedList<VisitedPlaceDto> VisitedPage { get; set; } =
            new([], 1, 20, 0);

        public Task<CheckInWriteResult> CreateCheckInAsync(
            Guid accountId,
            string placeId,
            CancellationToken cancellationToken)
        {
            CheckInWrites++;
            LastAccountId = accountId;
            return Task.FromResult(new CheckInWriteResult(CheckInStatus, CheckIn));
        }

        public Task<PagedList<VisitedPlaceDto>> GetVisitedPlacesAsync(
            Guid accountId,
            int pageNumber,
            int pageSize,
            CancellationToken cancellationToken)
        {
            VisitedReads++;
            LastAccountId = accountId;
            LastPageNumber = pageNumber;
            LastPageSize = pageSize;
            return Task.FromResult(VisitedPage);
        }

        public Task<ReviewWriteResult> UpsertReviewAsync(
            Guid accountId,
            string placeId,
            short rating,
            CancellationToken cancellationToken)
        {
            ReviewWrites++;
            LastAccountId = accountId;
            return Task.FromResult(ReviewResult);
        }
    }
}
