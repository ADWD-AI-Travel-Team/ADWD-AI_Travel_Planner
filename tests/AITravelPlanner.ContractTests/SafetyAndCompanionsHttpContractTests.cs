using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AITravelPlanner.Application.Auth;
using AITravelPlanner.Application.Me;
using AITravelPlanner.Infrastructure.Social;
using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AITravelPlanner.ContractTests;

public sealed class SafetyAndCompanionsHttpContractTests
{
    private static readonly Guid MemberA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid MemberB = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid AdminId = Guid.Parse("44444444-4444-4444-4444-444444444444");

    private const string SessionA = "aaaaaaaa111111111111111111111111";
    private const string SessionB = "bbbbbbbb222222222222222222222222";
    private const string AdminSession = "cccccccc444444444444444444444444";
    private const string FrontendOrigin = "https://frontend.example";
    private const string AdminOrigin = "https://admin.example";

    [Fact]
    public void Companion_and_safety_models_map_to_expected_tables_and_constraints()
    {
        using var context = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql("Host=localhost;Database=model_tests;Username=test;Password=test")
                .Options,
            new ConfigurationBuilder().Build());
        var model = context.GetService<IDesignTimeModel>().Model;

        Assert.Equal("member_blocks", model.FindEntityType(typeof(MemberBlock))?.GetTableName());
        Assert.Contains(model.FindEntityType(typeof(MemberBlock))!.GetCheckConstraints(), c => c.Name == "ck_member_blocks_not_self");
        Assert.Equal("member_reports", model.FindEntityType(typeof(MemberReport))?.GetTableName());
        Assert.Equal("report_resolutions", model.FindEntityType(typeof(ReportResolution))?.GetTableName());
        Assert.Equal("companion_discovery_settings", model.FindEntityType(typeof(CompanionDiscoverySetting))?.GetTableName());
        Assert.Equal("companion_interests", model.FindEntityType(typeof(CompanionInterest))?.GetTableName());
        Assert.Equal("companion_group_invitations", model.FindEntityType(typeof(CompanionGroupInvitation))?.GetTableName());
    }

    [Theory]
    [InlineData("""{"scores":[{"candidateIndex":0,"matchScore":72},{"candidateIndex":1,"matchScore":100}]}""", true)]
    [InlineData("""{"scores":[{"candidateIndex":0,"matchScore":72}]}""", false)]
    [InlineData("""{"scores":[{"candidateIndex":0,"matchScore":72},{"candidateIndex":0,"matchScore":80}]}""", false)]
    [InlineData("""{"scores":[{"candidateIndex":0,"matchScore":101},{"candidateIndex":1,"matchScore":50}]}""", false)]
    [InlineData("""{"scores":[{"candidateIndex":0,"matchScore":72,"reason":"extra"},{"candidateIndex":1,"matchScore":50}]}""", false)]
    [InlineData("""not-json""", false)]
    public void Match_score_validator_enforces_strict_schema(string json, bool expectedValid)
    {
        var indices = new HashSet<int> { 0, 1 };
        var result = OpenAiCompanionMatchScorer.ValidateModelOutput(json, indices);
        Assert.Equal(expectedValid, result is not null);
    }

    [Fact]
    public async Task Discovery_requires_opt_in_and_mutual_match_required_for_group_invite()
    {
        await using var host = new TestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);

        using var optedOutReq = new HttpRequestMessage(HttpMethod.Get, "/me/companions");
        optedOutReq.Headers.Add("Cookie", $"session_id={SessionA}");
        Assert.Equal(HttpStatusCode.Conflict, (await client.SendAsync(optedOutReq)).StatusCode);

        using var optInAReq = CreateMutation(HttpMethod.Put, "/me/companion-discovery", SessionA, csrf, new { optedIn = true });
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(optInAReq)).StatusCode);

        using var optInBReq = CreateMutation(HttpMethod.Put, "/me/companion-discovery", SessionB, csrf, new { optedIn = true });
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(optInBReq)).StatusCode);

        using var discoverReq = new HttpRequestMessage(HttpMethod.Get, "/me/companions?limit=10");
        discoverReq.Headers.Add("Cookie", $"session_id={SessionA}");
        using var discoverRes = await client.SendAsync(discoverReq);
        Assert.Equal(HttpStatusCode.OK, discoverRes.StatusCode);
        Assert.Equal("no-store", discoverRes.Headers.CacheControl?.ToString());

        // Group invite before mutual match -> 409
        var groupId = Guid.NewGuid().ToString();
        using var prematureInvite = CreateMutation(HttpMethod.Post, $"/me/companions/{MemberB:N}/group-invitations", SessionA, csrf, new { groupId });
        Assert.Equal(HttpStatusCode.Conflict, (await client.SendAsync(prematureInvite)).StatusCode);

        // Mutual interest -> matched
        using var interestA = CreateMutation(HttpMethod.Post, $"/me/companions/{MemberB:N}/interest", SessionA, csrf, body: null);
        using var interestARes = await client.SendAsync(interestA);
        Assert.Equal(HttpStatusCode.OK, interestARes.StatusCode);
        Assert.Equal("pending", JsonDocument.Parse(await interestARes.Content.ReadAsStringAsync()).RootElement.GetProperty("status").GetString());

        using var interestB = CreateMutation(HttpMethod.Post, $"/me/companions/{MemberA:N}/interest", SessionB, csrf, body: null);
        using var interestBRes = await client.SendAsync(interestB);
        Assert.Equal(HttpStatusCode.OK, interestBRes.StatusCode);
        Assert.Equal("matched", JsonDocument.Parse(await interestBRes.Content.ReadAsStringAsync()).RootElement.GetProperty("status").GetString());

        // Group invite after mutual match -> 201
        using var inviteReq = CreateMutation(HttpMethod.Post, $"/me/companions/{MemberB:N}/group-invitations", SessionA, csrf, new { groupId });
        using var inviteRes = await client.SendAsync(inviteReq);
        Assert.Equal(HttpStatusCode.Created, inviteRes.StatusCode);
    }

    [Fact]
    public async Task Blocks_and_reports_enforce_auth_roles_and_idempotency()
    {
        await using var host = new TestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);

        using var selfBlock = CreateMutation(HttpMethod.Put, $"/me/blocks/{MemberA:N}", SessionA, csrf, body: null);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(selfBlock)).StatusCode);

        using var blockReq = CreateMutation(HttpMethod.Put, $"/me/blocks/{MemberB:N}", SessionA, csrf, body: null);
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(blockReq)).StatusCode);

        using var reportReq = CreateMutation(HttpMethod.Post, "/me/reports", SessionA, csrf, new
        {
            targetType = "member",
            targetId = MemberB.ToString("N"),
            reason = "harassment",
            details = "Test report"
        });
        using var reportRes = await client.SendAsync(reportReq);
        Assert.Equal(HttpStatusCode.Accepted, reportRes.StatusCode);
        var reportId = JsonDocument.Parse(await reportRes.Content.ReadAsStringAsync()).RootElement.GetProperty("reportId").GetString()!;

        using var duplicateReq = CreateMutation(HttpMethod.Post, "/me/reports", SessionA, csrf, new
        {
            targetType = "member",
            targetId = MemberB.ToString("N"),
            reason = "spam",
            details = "Duplicate"
        });
        Assert.Equal(HttpStatusCode.Conflict, (await client.SendAsync(duplicateReq)).StatusCode);

        using var memberQueue = new HttpRequestMessage(HttpMethod.Get, "/admin/reports");
        memberQueue.Headers.Add("Cookie", $"session_id={SessionA}");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(memberQueue)).StatusCode);

        using var adminQueue = new HttpRequestMessage(HttpMethod.Get, "/admin/reports?status=open");
        adminQueue.Headers.Add("Cookie", $"session_id={AdminSession}");
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(adminQueue)).StatusCode);

        using var resolveReq = CreateMutation(HttpMethod.Put, $"/admin/reports/{reportId}/resolution", AdminSession, csrf, new
        {
            decision = "no-action",
            internalNote = "Reviewed."
        }, origin: AdminOrigin);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(resolveReq)).StatusCode);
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
        var token = body.RootElement.GetProperty("requestToken").GetString()!;
        var cookie = string.Join("; ", response.Headers.GetValues("Set-Cookie").Select(v => v.Split(';', 2)[0]));
        return (token, cookie);
    }

    private sealed class TestHost : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Auth:FrontendOrigin"] = FrontendOrigin,
                    ["Auth:AdminOrigin"] = AdminOrigin
                });
            });
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IAuthService>();
                services.AddSingleton<IAuthService, FakeAuthService>();
                services.RemoveAll<ISafetyService>();
                services.AddSingleton<ISafetyService, FakeSafetyService>();
                services.RemoveAll<ICompanionService>();
                services.AddSingleton<ICompanionService, FakeCompanionService>();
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
                SessionA => MemberA,
                SessionB => MemberB,
                AdminSession => AdminId,
                _ => null
            });
        public Task<AuthResult> RegisterAsync(CreateAccountRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<AuthResult> SignInAsync(SignInRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> RevokeSessionAsync(string? sessionId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeUserStore : IUserRoleStore<User>
    {
        private static readonly Dictionary<Guid, (User User, string[] Roles)> Users = new()
        {
            [MemberA] = (new User { Id = MemberA, UserName = "a" }, ["member"]),
            [MemberB] = (new User { Id = MemberB, UserName = "b" }, ["member"]),
            [AdminId] = (new User { Id = AdminId, UserName = "admin" }, ["administrator"])
        };
        public Task<User?> FindByIdAsync(string userId, CancellationToken cancellationToken) => Task.FromResult(Guid.TryParse(userId, out var id) && Users.TryGetValue(id, out var e) ? e.User : null);
        public Task<bool> IsInRoleAsync(User user, string roleName, CancellationToken cancellationToken) => Task.FromResult(Users.TryGetValue(user.Id, out var e) && e.Roles.Contains(roleName, StringComparer.OrdinalIgnoreCase));
        public Task<IList<string>> GetRolesAsync(User user, CancellationToken cancellationToken) => Task.FromResult<IList<string>>(Users.TryGetValue(user.Id, out var e) ? e.Roles.ToList() : []);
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

    private sealed class FakeSafetyService : ISafetyService
    {
        private readonly HashSet<(Guid, Guid)> _blocks = [];
        private readonly List<AdminReportResponse> _reports = [];

        public Task<IReadOnlyList<BlockedMemberResponse>> ListBlocksAsync(Guid accountId, CancellationToken ct) => Task.FromResult<IReadOnlyList<BlockedMemberResponse>>([]);
        public Task<int> BlockMemberAsync(Guid accountId, Guid targetMemberId, CancellationToken ct)
        {
            if (accountId == targetMemberId) return Task.FromResult(400);
            _blocks.Add((accountId, targetMemberId));
            return Task.FromResult(0);
        }
        public Task<int> UnblockMemberAsync(Guid accountId, Guid targetMemberId, CancellationToken ct) { _blocks.Remove((accountId, targetMemberId)); return Task.FromResult(0); }
        public Task<bool> IsMutuallyBlockedAsync(Guid a, Guid b, CancellationToken ct) => Task.FromResult(_blocks.Contains((a, b)) || _blocks.Contains((b, a)));
        public Task<HashSet<Guid>> GetBlockedPeerIdsAsync(Guid accountId, CancellationToken ct) => Task.FromResult(new HashSet<Guid>());
        public Task<(ReportCreatedResponse?, string?, int)> CreateReportAsync(Guid reporterId, CreateReportRequest req, CancellationToken ct)
        {
            var existing = _reports.FirstOrDefault(r => r.ReporterAccountId == reporterId.ToString("N") && r.TargetId == req.TargetId && r.Status == "open");
            if (existing is not null) return Task.FromResult<(ReportCreatedResponse?, string?, int)>((null, existing.ReportId, 409));
            var id = Guid.NewGuid().ToString("N");
            _reports.Add(new AdminReportResponse(id, reporterId.ToString("N"), "Member", req.TargetType!, req.TargetId!, req.Reason!, req.Details, "open", DateTimeOffset.UtcNow, null, null, null, null));
            return Task.FromResult<(ReportCreatedResponse?, string?, int)>((new ReportCreatedResponse(id, "open"), null, 0));
        }
        public Task<MemberReportStatusResponse?> GetOwnReportAsync(Guid reporterId, Guid reportId, CancellationToken ct) => Task.FromResult<MemberReportStatusResponse?>(null);
        public Task<IReadOnlyList<AdminReportResponse>> ListAdminReportsAsync(string? status, int limit, CancellationToken ct) => Task.FromResult<IReadOnlyList<AdminReportResponse>>(_reports);
        public Task<(AdminReportResponse?, int)> ResolveReportAsync(Guid adminId, Guid reportId, ResolveReportRequest req, CancellationToken ct)
        {
            var idx = _reports.FindIndex(r => r.ReportId == reportId.ToString("N"));
            if (idx < 0) return Task.FromResult<(AdminReportResponse?, int)>((null, 404));
            var updated = _reports[idx] with { Status = "resolved", ResolvedAt = DateTimeOffset.UtcNow, ResolutionDecision = req.Decision, ResolutionNote = req.InternalNote };
            _reports[idx] = updated;
            return Task.FromResult<(AdminReportResponse?, int)>((updated, 0));
        }
    }

    private sealed class FakeCompanionService : ICompanionService
    {
        private readonly HashSet<Guid> _optedIn = [];
        private readonly HashSet<(Guid, Guid)> _interests = [];

        public Task<CompanionDiscoverySettingResponse> GetDiscoverySettingAsync(Guid accountId, CancellationToken ct) => Task.FromResult(new CompanionDiscoverySettingResponse(_optedIn.Contains(accountId)));
        public Task<CompanionDiscoverySettingResponse> SetDiscoverySettingAsync(Guid accountId, bool optedIn, CancellationToken ct)
        {
            if (optedIn) _optedIn.Add(accountId); else _optedIn.Remove(accountId);
            return Task.FromResult(new CompanionDiscoverySettingResponse(optedIn));
        }
        public Task<(CompanionDiscoveryResponse?, int)> DiscoverAsync(Guid accountId, int limit, CancellationToken ct)
        {
            if (!_optedIn.Contains(accountId)) return Task.FromResult<(CompanionDiscoveryResponse?, int)>((null, 409));
            return Task.FromResult<(CompanionDiscoveryResponse?, int)>((new CompanionDiscoveryResponse([new CompanionCardResponse(MemberB.ToString("N"), "B", ["coffee"], 80, "none")], null), 0));
        }
        public Task<(CompanionInterestResponse?, int)> ExpressInterestAsync(Guid accountId, Guid targetId, CancellationToken ct)
        {
            if (!_optedIn.Contains(accountId)) return Task.FromResult<(CompanionInterestResponse?, int)>((null, 409));
            _interests.Add((accountId, targetId));
            var matched = _interests.Contains((targetId, accountId));
            return Task.FromResult<(CompanionInterestResponse?, int)>((new CompanionInterestResponse(targetId.ToString("N"), matched ? "matched" : "pending"), 0));
        }
        public Task<int> WithdrawInterestAsync(Guid accountId, Guid targetId, CancellationToken ct) { _interests.Remove((accountId, targetId)); return Task.FromResult(0); }
        public Task<(CompanionMatchesResponse?, int)> ListMatchesAsync(Guid accountId, CancellationToken ct) => Task.FromResult<(CompanionMatchesResponse?, int)>((new CompanionMatchesResponse([]), 0));
        public Task<(CompanionGroupInviteItemResponse?, int, string?)> SendGroupInvitationAsync(Guid accountId, Guid sessionId, Guid targetId, Guid groupId, Guid key, CancellationToken ct)
        {
            if (!_interests.Contains((accountId, targetId)) || !_interests.Contains((targetId, accountId)))
                return Task.FromResult<(CompanionGroupInviteItemResponse?, int, string?)>((null, 409, "Mutual match required."));
            return Task.FromResult<(CompanionGroupInviteItemResponse?, int, string?)>((new CompanionGroupInviteItemResponse(Guid.NewGuid().ToString("N"), groupId.ToString(), "Weekend Group", "http://localhost:5173/group-invitations#token=abc", DateTimeOffset.UtcNow.AddDays(7), DateTimeOffset.UtcNow, true), 0, null));
        }
    }
}
