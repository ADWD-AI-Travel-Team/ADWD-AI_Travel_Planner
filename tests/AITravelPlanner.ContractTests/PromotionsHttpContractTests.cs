using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AITravelPlanner.Application.Auth;
using AITravelPlanner.Application.Me;
using Domain.Entities;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AITravelPlanner.ContractTests;

public sealed class PromotionsHttpContractTests
{
    private static readonly Guid BusinessAccountId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid OtherBusinessId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid MemberAccountId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid AdminAccountId = Guid.Parse("44444444-4444-4444-4444-444444444444");

    private const string BusinessSession = "business-session";
    private const string OtherBusinessSession = "other-business-session";
    private const string MemberSession = "member-session";
    private const string AdminSession = "admin-session";
    private const string FrontendOrigin = "https://frontend.example";
    private const string AdminOrigin = "https://admin.example";

    [Fact]
    public async Task Create_promotion_requires_session_business_role_and_valid_csrf()
    {
        await using var host = new PromotionsTestHost();
        using var client = host.CreateHttpsClient();

        using var anonResponse = await client.PostAsJsonAsync(
            "/business/promotions",
            new { title = "Weekend offer", text = "Come visit.", placeId = "place-001" });
        Assert.Equal(HttpStatusCode.Unauthorized, anonResponse.StatusCode);
        Assert.Equal("no-store", anonResponse.Headers.CacheControl?.ToString());

        var csrf = await GetCsrfAsync(client);
        using var memberReq = CreateMutation(
            HttpMethod.Post,
            "/business/promotions",
            MemberSession,
            csrf,
            new { title = "Weekend offer", text = "Come visit.", placeId = "place-001" });
        using var memberResponse = await client.SendAsync(memberReq);
        Assert.Equal(HttpStatusCode.Forbidden, memberResponse.StatusCode);

        using var missingCsrfReq = new HttpRequestMessage(HttpMethod.Post, "/business/promotions")
        {
            Content = JsonContent.Create(new { title = "Weekend offer", text = "Come visit.", placeId = "place-001" })
        };
        missingCsrfReq.Headers.Add("Cookie", $"session_id={BusinessSession}");
        using var missingCsrfResponse = await client.SendAsync(missingCsrfReq);
        Assert.Equal(HttpStatusCode.Forbidden, missingCsrfResponse.StatusCode);
    }

    [Fact]
    public async Task Business_can_create_list_view_and_withdraw_promotion_preserving_place_id()
    {
        await using var host = new PromotionsTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);

        using var createReq = CreateMutation(
            HttpMethod.Post,
            "/business/promotions",
            BusinessSession,
            csrf,
            new { title = "Weekend tasting", text = "Try our new menu.", placeId = "place-001" });
        using var createResponse = await client.SendAsync(createReq);
        Assert.Equal(HttpStatusCode.Accepted, createResponse.StatusCode);
        Assert.Equal("no-store", createResponse.Headers.CacheControl?.ToString());

        using var createdJson = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync());
        var promotionId = createdJson.RootElement.GetProperty("promotionId").GetString()!;
        Assert.Equal("pending", createdJson.RootElement.GetProperty("status").GetString());
        Assert.Equal("place-001", createdJson.RootElement.GetProperty("placeId").GetString());

        using var listReq = new HttpRequestMessage(HttpMethod.Get, "/business/promotions?limit=50");
        listReq.Headers.Add("Cookie", $"session_id={BusinessSession}");
        using var listResponse = await client.SendAsync(listReq);
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        Assert.Equal("no-store", listResponse.Headers.CacheControl?.ToString());
        using var listJson = JsonDocument.Parse(await listResponse.Content.ReadAsStringAsync());
        Assert.Single(listJson.RootElement.GetProperty("items").EnumerateArray());

        using var otherGetReq = new HttpRequestMessage(HttpMethod.Get, $"/business/promotions/{promotionId}");
        otherGetReq.Headers.Add("Cookie", $"session_id={OtherBusinessSession}");
        using var otherGetResponse = await client.SendAsync(otherGetReq);
        Assert.Equal(HttpStatusCode.NotFound, otherGetResponse.StatusCode);

        using var ownerGetReq = new HttpRequestMessage(HttpMethod.Get, $"/business/promotions/{promotionId}");
        ownerGetReq.Headers.Add("Cookie", $"session_id={BusinessSession}");
        using var ownerGetResponse = await client.SendAsync(ownerGetReq);
        Assert.Equal(HttpStatusCode.OK, ownerGetResponse.StatusCode);

        using var withdrawReq = CreateMutation(
            HttpMethod.Delete,
            $"/business/promotions/{promotionId}",
            BusinessSession,
            csrf,
            body: null);
        using var withdrawResponse = await client.SendAsync(withdrawReq);
        Assert.Equal(HttpStatusCode.NoContent, withdrawResponse.StatusCode);
    }

    [Fact]
    public async Task List_own_promotions_enforces_business_role_and_query_validation()
    {
        await using var host = new PromotionsTestHost();
        using var client = host.CreateHttpsClient();

        using var memberReq = new HttpRequestMessage(HttpMethod.Get, "/business/promotions");
        memberReq.Headers.Add("Cookie", $"session_id={MemberSession}");
        using var memberResponse = await client.SendAsync(memberReq);
        Assert.Equal(HttpStatusCode.Forbidden, memberResponse.StatusCode);

        using var badLimitReq = new HttpRequestMessage(HttpMethod.Get, "/business/promotions?limit=999");
        badLimitReq.Headers.Add("Cookie", $"session_id={BusinessSession}");
        using var badLimitResponse = await client.SendAsync(badLimitReq);
        Assert.Equal(HttpStatusCode.BadRequest, badLimitResponse.StatusCode);

        using var badStatusReq = new HttpRequestMessage(HttpMethod.Get, "/business/promotions?status=unknown");
        badStatusReq.Headers.Add("Cookie", $"session_id={BusinessSession}");
        using var badStatusResponse = await client.SendAsync(badStatusReq);
        Assert.Equal(HttpStatusCode.BadRequest, badStatusResponse.StatusCode);
    }

    [Fact]
    public async Task Admin_queue_and_decision_enforce_role_and_conflict_rules()
    {
        await using var host = new PromotionsTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);

        using var createReq = CreateMutation(
            HttpMethod.Post,
            "/business/promotions",
            BusinessSession,
            csrf,
            new { title = "Sunset jazz", text = "Live music Friday.", placeId = "place-002" });
        using var createResponse = await client.SendAsync(createReq);
        using var createdJson = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync());
        var promotionId = createdJson.RootElement.GetProperty("promotionId").GetString()!;

        using var memberQueueReq = new HttpRequestMessage(HttpMethod.Get, "/admin/promotions?status=pending&limit=20");
        memberQueueReq.Headers.Add("Cookie", $"session_id={MemberSession}");
        using var memberQueueResponse = await client.SendAsync(memberQueueReq);
        Assert.Equal(HttpStatusCode.Forbidden, memberQueueResponse.StatusCode);

        using var adminQueueReq = new HttpRequestMessage(HttpMethod.Get, "/admin/promotions?status=pending&limit=20");
        adminQueueReq.Headers.Add("Cookie", $"session_id={AdminSession}");
        using var adminQueueResponse = await client.SendAsync(adminQueueReq);
        Assert.Equal(HttpStatusCode.OK, adminQueueResponse.StatusCode);
        Assert.Equal("no-store", adminQueueResponse.Headers.CacheControl?.ToString());

        using var approveReq = CreateMutation(
            HttpMethod.Put,
            $"/admin/promotions/{promotionId}/decision",
            AdminSession,
            csrf,
            new { decision = "approved", reason = (string?)null },
            origin: AdminOrigin);
        using var approveResponse = await client.SendAsync(approveReq);
        Assert.Equal(HttpStatusCode.OK, approveResponse.StatusCode);
        using var approvedJson = JsonDocument.Parse(await approveResponse.Content.ReadAsStringAsync());
        Assert.Equal("approved", approvedJson.RootElement.GetProperty("status").GetString());
        Assert.Equal("place-002", approvedJson.RootElement.GetProperty("placeId").GetString());

        using var badOriginReq = CreateMutation(
            HttpMethod.Put,
            $"/admin/promotions/{promotionId}/decision",
            AdminSession,
            csrf,
            new { decision = "rejected", reason = "Should fail origin check." },
            origin: "https://evil.example");
        using var badOriginResponse = await client.SendAsync(badOriginReq);
        Assert.Equal(HttpStatusCode.BadRequest, badOriginResponse.StatusCode);

        using var conflictReq = CreateMutation(
            HttpMethod.Put,
            $"/admin/promotions/{promotionId}/decision",
            AdminSession,
            csrf,
            new { decision = "rejected", reason = "Changed my mind." },
            origin: AdminOrigin);
        using var conflictResponse = await client.SendAsync(conflictReq);
        Assert.Equal(HttpStatusCode.Conflict, conflictResponse.StatusCode);
    }

    [Fact]
    public async Task Create_promotion_maps_service_failures_to_expected_http_statuses()
    {
        await using var host = new PromotionsTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);

        host.Promotions.NextCreateFailure = 404;
        using var notFoundReq = CreateMutation(
            HttpMethod.Post,
            "/business/promotions",
            BusinessSession,
            csrf,
            new { title = "Bad place", text = "Text", placeId = "missing" });
        using var notFoundResponse = await client.SendAsync(notFoundReq);
        Assert.Equal(HttpStatusCode.NotFound, notFoundResponse.StatusCode);

        host.Promotions.NextCreateFailure = 429;
        using var rateReq = CreateMutation(
            HttpMethod.Post,
            "/business/promotions",
            BusinessSession,
            csrf,
            new { title = "Too many", text = "Text", placeId = (string?)null });
        using var rateResponse = await client.SendAsync(rateReq);
        Assert.Equal(HttpStatusCode.TooManyRequests, rateResponse.StatusCode);
    }

    [Fact]
    public async Task Feed_requires_session_and_returns_no_store_with_promotional_flag()
    {
        await using var host = new PromotionsTestHost();
        using var client = host.CreateHttpsClient();

        using var anonResponse = await client.GetAsync("/feed");
        Assert.Equal(HttpStatusCode.Unauthorized, anonResponse.StatusCode);

        using var memberReq = new HttpRequestMessage(HttpMethod.Get, "/feed");
        memberReq.Headers.Add("Cookie", $"session_id={MemberSession}");
        using var memberResponse = await client.SendAsync(memberReq);
        Assert.Equal(HttpStatusCode.OK, memberResponse.StatusCode);
        Assert.Equal("no-store", memberResponse.Headers.CacheControl?.ToString());
        using var json = JsonDocument.Parse(await memberResponse.Content.ReadAsStringAsync());
        var first = json.RootElement.GetProperty("items")[0];
        Assert.True(first.GetProperty("isPromotional").GetBoolean());
        Assert.Equal("Weekend tasting", first.GetProperty("title").GetString());
    }

    private static HttpRequestMessage CreateMutation(
        HttpMethod method,
        string path,
        string sessionId,
        (string Token, string Cookie) csrf,
        object? body,
        string? origin = null)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Add("Cookie", $"session_id={sessionId}; {csrf.Cookie}");
        request.Headers.Add("X-CSRF-TOKEN", csrf.Token);
        request.Headers.Add("Origin", origin ?? FrontendOrigin);
        if (body is not null)
            request.Content = JsonContent.Create(body);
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

    private sealed class PromotionsTestHost : WebApplicationFactory<Program>
    {
        public FakePromotions Promotions { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, configuration) =>
            {
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Auth:FrontendOrigin"] = FrontendOrigin,
                    ["Auth:AdminOrigin"] = AdminOrigin
                });
            });
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IAuthService>();
                services.AddSingleton<IAuthService, FakeAuthService>();
                services.RemoveAll<IPromotions>();
                services.AddSingleton<IPromotions>(Promotions);
                services.RemoveAll<IMomentPosts>();
                services.AddSingleton<IMomentPosts, FakeMomentPosts>();
                services.RemoveAll<IUserStore<User>>();
                services.AddSingleton<IUserStore<User>, FakeUserStore>();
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
        public Task<Guid?> GetAccountIdForSessionAsync(string? sessionId, CancellationToken cancellationToken)
            => Task.FromResult<Guid?>(sessionId switch
            {
                BusinessSession => BusinessAccountId,
                OtherBusinessSession => OtherBusinessId,
                MemberSession => MemberAccountId,
                AdminSession => AdminAccountId,
                _ => null
            });

        public Task<AuthResult> RegisterAsync(CreateAccountRequest request, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<AuthResult> SignInAsync(SignInRequest request, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<bool> RevokeSessionAsync(string? sessionId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class FakeUserStore : IUserRoleStore<User>
    {
        private static readonly Dictionary<Guid, (User User, string[] Roles)> Users = new()
        {
            [BusinessAccountId] = (new User { Id = BusinessAccountId, UserName = "biz1" }, ["business"]),
            [OtherBusinessId] = (new User { Id = OtherBusinessId, UserName = "biz2" }, ["business"]),
            [MemberAccountId] = (new User { Id = MemberAccountId, UserName = "member1" }, ["member"]),
            [AdminAccountId] = (new User { Id = AdminAccountId, UserName = "admin1" }, ["administrator"])
        };

        public Task<User?> FindByIdAsync(string userId, CancellationToken cancellationToken)
            => Task.FromResult(Guid.TryParse(userId, out var id) && Users.TryGetValue(id, out var entry) ? entry.User : null);

        public Task<bool> IsInRoleAsync(User user, string roleName, CancellationToken cancellationToken)
            => Task.FromResult(Users.TryGetValue(user.Id, out var entry) && entry.Roles.Contains(roleName, StringComparer.OrdinalIgnoreCase));

        public Task<IList<string>> GetRolesAsync(User user, CancellationToken cancellationToken)
            => Task.FromResult<IList<string>>(Users.TryGetValue(user.Id, out var entry) ? entry.Roles.ToList() : []);

        public Task AddToRoleAsync(User user, string roleName, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IdentityResult> CreateAsync(User user, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IdentityResult> DeleteAsync(User user, CancellationToken cancellationToken) => throw new NotSupportedException();
        public void Dispose() { }
        public Task<User?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<string?> GetNormalizedUserNameAsync(User user, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<string> GetUserIdAsync(User user, CancellationToken cancellationToken) => Task.FromResult(user.Id.ToString());
        public Task<string?> GetUserNameAsync(User user, CancellationToken cancellationToken) => Task.FromResult(user.UserName);
        public Task<IList<User>> GetUsersInRoleAsync(string roleName, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task RemoveFromRoleAsync(User user, string roleName, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task SetNormalizedUserNameAsync(User user, string? normalizedName, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task SetUserNameAsync(User user, string? userName, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IdentityResult> UpdateAsync(User user, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakePromotions : IPromotions
    {
        private readonly List<(Guid OwnerId, PromotionResponse Response)> _items = [];
        public int NextCreateFailure { get; set; }

        public Task<(PromotionResponse? Promotion, int FailureStatus)> CreateAsync(Guid accountId, CreatePromotionRequest request, CancellationToken cancellationToken)
        {
            if (NextCreateFailure != 0)
            {
                var status = NextCreateFailure;
                NextCreateFailure = 0;
                return Task.FromResult<(PromotionResponse?, int)>((null, status));
            }
            var response = new PromotionResponse(
                Guid.NewGuid().ToString("N"),
                "promotion",
                request.Title ?? "",
                request.Text ?? "",
                request.PlaceId,
                "pending",
                DateTimeOffset.UtcNow,
                null);
            _items.Add((accountId, response));
            return Task.FromResult<(PromotionResponse?, int)>((response, 0));
        }

        public Task<PromotionResponse?> GetAsync(Guid accountId, Guid postId, bool administrator, CancellationToken cancellationToken)
        {
            var id = postId.ToString("N");
            var match = _items.FirstOrDefault(x => x.Response.PromotionId == id && (administrator || x.OwnerId == accountId));
            return Task.FromResult<PromotionResponse?>(match.Response);
        }

        public Task<IReadOnlyList<PromotionResponse>> ListMineAsync(Guid accountId, string? status, int limit, CancellationToken cancellationToken)
        {
            var results = _items
                .Where(x => x.OwnerId == accountId && (status is null || x.Response.Status == status))
                .Select(x => x.Response)
                .Take(limit)
                .ToList();
            return Task.FromResult<IReadOnlyList<PromotionResponse>>(results);
        }

        public Task<IReadOnlyList<PromotionResponse>> ListAsync(string? status, int limit, CancellationToken cancellationToken)
        {
            var results = _items
                .Where(x => status is null || x.Response.Status == status)
                .Select(x => x.Response)
                .Take(limit)
                .ToList();
            return Task.FromResult<IReadOnlyList<PromotionResponse>>(results);
        }

        public Task<(PromotionResponse? Promotion, int FailureStatus)> DecideAsync(Guid adminAccountId, Guid postId, PromotionDecisionRequest request, CancellationToken cancellationToken)
        {
            var id = postId.ToString("N");
            var index = _items.FindIndex(x => x.Response.PromotionId == id && x.Response.WithdrawnAt is null);
            if (index < 0) return Task.FromResult<(PromotionResponse?, int)>((null, 404));
            var current = _items[index];
            var decision = request.Decision?.Trim().ToLowerInvariant();
            if (current.Response.Status != "pending")
                return Task.FromResult<(PromotionResponse?, int)>(current.Response.Status == decision ? (current.Response, 0) : (null, 409));
            var updated = current.Response with { Status = decision! };
            _items[index] = (current.OwnerId, updated);
            return Task.FromResult<(PromotionResponse?, int)>((updated, 0));
        }

        public Task<int> WithdrawAsync(Guid accountId, Guid postId, CancellationToken cancellationToken)
        {
            var id = postId.ToString("N");
            var index = _items.FindIndex(x => x.Response.PromotionId == id && x.OwnerId == accountId);
            if (index < 0) return Task.FromResult(404);
            var current = _items[index];
            _items[index] = (current.OwnerId, current.Response with { WithdrawnAt = current.Response.WithdrawnAt ?? DateTimeOffset.UtcNow });
            return Task.FromResult(0);
        }
    }

    private sealed class FakeMomentPosts : IMomentPosts
    {
        public Task<(MomentResponse? Post, bool PlaceUnavailable)> CreateAsync(Guid accountId, string? text, string? placeId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<MomentResponse>> ListAsync(Guid viewerAccountId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<MomentResponse>>(
            [
                new MomentResponse(
                    Guid.NewGuid().ToString("N"),
                    "promotion",
                    "Weekend tasting",
                    "Try our new menu this Saturday.",
                    "place-001",
                    DateTimeOffset.UtcNow,
                    IsPromotional: true)
            ]);
    }
}
