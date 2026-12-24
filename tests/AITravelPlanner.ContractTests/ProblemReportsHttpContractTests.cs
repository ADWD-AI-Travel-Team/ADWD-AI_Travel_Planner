using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AITravelPlanner.Application.Auth;
using AITravelPlanner.Application.Me;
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

public sealed class ProblemReportsHttpContractTests
{
    private static readonly Guid MemberId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid AdminId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid RunId = Guid.Parse("99999999-9999-9999-9999-999999999999");

    private const string MemberSession = "aaaaaaaa111111111111111111111111";
    private const string AdminSession = "cccccccc444444444444444444444444";
    private const string FrontendOrigin = "https://frontend.example";

    [Fact]
    public void Problem_report_model_maps_to_problem_reports_table_with_reason_check()
    {
        using var context = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql("Host=localhost;Database=model_tests;Username=test;Password=test")
                .Options,
            new ConfigurationBuilder().Build());
        var model = context.GetService<IDesignTimeModel>().Model;

        var entity = model.FindEntityType(typeof(ProblemReport));
        Assert.NotNull(entity);
        Assert.Equal("problem_reports", entity.GetTableName());
        Assert.Contains(entity.GetCheckConstraints(), c => c.Name == "ck_problem_reports_reason");
    }

    [Fact]
    public async Task Member_can_submit_stop_problem_report_linked_to_run_and_admin_can_list_it()
    {
        await using var host = new TestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);

        using var createReq = CreateMutation(HttpMethod.Post, "/me/problem-reports", MemberSession, csrf, new
        {
            runId = RunId.ToString("D"),
            placeId = "p003",
            reason = "closed",
            note = "Gate was locked."
        });
        using var createRes = await client.SendAsync(createReq);
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        Assert.Equal("no-store", createRes.Headers.CacheControl?.ToString());

        using var createdJson = JsonDocument.Parse(await createRes.Content.ReadAsStringAsync());
        Assert.Equal(RunId.ToString("D"), createdJson.RootElement.GetProperty("runId").GetString());
        Assert.Equal($"{{runId=\"{RunId:D}\"}}", createdJson.RootElement.GetProperty("logQueryFilter").GetString());

        using var memberAdminReq = new HttpRequestMessage(HttpMethod.Get, "/admin/problem-reports");
        memberAdminReq.Headers.Add("Cookie", $"session_id={MemberSession}");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(memberAdminReq)).StatusCode);

        using var adminReq = new HttpRequestMessage(HttpMethod.Get, "/admin/problem-reports");
        adminReq.Headers.Add("Cookie", $"session_id={AdminSession}");
        using var adminRes = await client.SendAsync(adminReq);
        Assert.Equal(HttpStatusCode.OK, adminRes.StatusCode);
        using var adminJson = JsonDocument.Parse(await adminRes.Content.ReadAsStringAsync());
        Assert.Single(adminJson.RootElement.GetProperty("items").EnumerateArray());
    }

    private static HttpRequestMessage CreateMutation(
        HttpMethod method,
        string path,
        string sessionId,
        (string Token, string Cookie) csrf,
        object? body)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Add("Cookie", $"session_id={sessionId}; {csrf.Cookie}");
        request.Headers.Add("X-CSRF-TOKEN", csrf.Token);
        request.Headers.Add("Origin", FrontendOrigin);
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
                cfg.AddInMemoryCollection(new Dictionary<string, string?> { ["Auth:FrontendOrigin"] = FrontendOrigin }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IAuthService>();
                services.AddSingleton<IAuthService, FakeAuthService>();
                services.RemoveAll<IProblemReportService>();
                services.AddSingleton<IProblemReportService, FakeProblemReportService>();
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
        public Task<Guid?> GetAccountIdForSessionAsync(string? sessionId, CancellationToken ct)
            => Task.FromResult<Guid?>(sessionId == MemberSession ? MemberId : sessionId == AdminSession ? AdminId : null);
        public Task<AuthResult> RegisterAsync(CreateAccountRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<AuthResult> SignInAsync(SignInRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> RevokeSessionAsync(string? sessionId, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeUserStore : IUserRoleStore<User>
    {
        private static readonly Dictionary<Guid, (User User, string[] Roles)> Users = new()
        {
            [MemberId] = (new User { Id = MemberId, UserName = "m" }, ["member"]),
            [AdminId] = (new User { Id = AdminId, UserName = "a" }, ["administrator"])
        };
        public Task<User?> FindByIdAsync(string userId, CancellationToken ct) => Task.FromResult(Guid.TryParse(userId, out var id) && Users.TryGetValue(id, out var e) ? e.User : null);
        public Task<bool> IsInRoleAsync(User user, string roleName, CancellationToken ct) => Task.FromResult(Users.TryGetValue(user.Id, out var e) && e.Roles.Contains(roleName, StringComparer.OrdinalIgnoreCase));
        public Task<IList<string>> GetRolesAsync(User user, CancellationToken ct) => Task.FromResult<IList<string>>(Users.TryGetValue(user.Id, out var e) ? e.Roles.ToList() : []);
        public Task AddToRoleAsync(User user, string roleName, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> CreateAsync(User user, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> DeleteAsync(User user, CancellationToken ct) => throw new NotSupportedException();
        public void Dispose() { }
        public Task<User?> FindByNameAsync(string normalizedUserName, CancellationToken ct) => throw new NotSupportedException();
        public Task<string?> GetNormalizedUserNameAsync(User user, CancellationToken ct) => throw new NotSupportedException();
        public Task<string> GetUserIdAsync(User user, CancellationToken ct) => Task.FromResult(user.Id.ToString());
        public Task<string?> GetUserNameAsync(User user, CancellationToken ct) => Task.FromResult(user.UserName);
        public Task<IList<User>> GetUsersInRoleAsync(string roleName, CancellationToken ct) => throw new NotSupportedException();
        public Task RemoveFromRoleAsync(User user, string roleName, CancellationToken ct) => throw new NotSupportedException();
        public Task SetNormalizedUserNameAsync(User user, string? normalizedName, CancellationToken ct) => throw new NotSupportedException();
        public Task SetUserNameAsync(User user, string? userName, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> UpdateAsync(User user, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeProblemReportService : IProblemReportService
    {
        private readonly List<ProblemReportResponse> _items = [];

        public Task<(ProblemReportResponse? Report, int FailureStatus)> CreateAsync(Guid accountId, CreateProblemReportRequest request, CancellationToken ct)
        {
            var runId = Guid.Parse(request.RunId!);
            var item = new ProblemReportResponse(
                Guid.NewGuid().ToString("N"),
                runId.ToString("D"),
                request.PlaceId!,
                request.Reason!,
                request.ScheduleId,
                request.Note,
                DateTimeOffset.UtcNow,
                $"{{runId=\"{runId:D}\"}}");
            _items.Add(item);
            return Task.FromResult<(ProblemReportResponse?, int)>((item, 0));
        }

        public Task<IReadOnlyList<ProblemReportResponse>> ListMineAsync(Guid accountId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<ProblemReportResponse>>(_items);

        public Task<IReadOnlyList<ProblemReportResponse>> ListAllAsync(int limit, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<ProblemReportResponse>>(_items);
    }
}
