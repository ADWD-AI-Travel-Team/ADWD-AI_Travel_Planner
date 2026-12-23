using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AITravelPlanner.Application.Auth;
using AITravelPlanner.Application.Me;
using AITravelPlanner.Infrastructure.Social;
using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AITravelPlanner.ContractTests;

public sealed class CommentsHttpContractTests
{
    private static readonly Guid AuthorAccountId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid OtherAccountId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private const string AuthorSession = "author-session";
    private const string OtherSession = "other-session";
    private const string FrontendOrigin = "https://frontend.example";

    [Fact]
    public void Post_comment_model_maps_to_post_comments_table_with_length_check()
    {
        using var context = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql("Host=localhost;Database=model_tests;Username=test;Password=test")
                .Options,
            new ConfigurationBuilder().Build());
        var model = context.GetService<IDesignTimeModel>().Model;

        var entity = model.FindEntityType(typeof(PostComment));
        Assert.NotNull(entity);
        Assert.Equal("post_comments", entity.GetTableName());
        Assert.Contains(entity.GetCheckConstraints(), c => c.Name == "ck_post_comments_text_length");
    }

    [Theory]
    [InlineData("moment", null, false, false, true)]
    [InlineData("moment", null, true, false, false)]
    [InlineData("promotion", "approved", false, false, true)]
    [InlineData("promotion", "pending", false, false, false)]
    [InlineData("promotion", "rejected", false, false, false)]
    [InlineData("promotion", "approved", false, true, false)]
    [InlineData("promotion", "approved", true, false, false)]
    public void Only_active_moments_and_approved_non_withdrawn_promotions_are_commentable(
        string kind,
        string? moderationStatus,
        bool deleted,
        bool withdrawn,
        bool expected)
    {
        var post = new Post
        {
            PostId = Guid.NewGuid(),
            Kind = kind,
            ModerationStatus = moderationStatus,
            DeletedAt = deleted ? DateTimeOffset.UtcNow : null,
            WithdrawnAt = withdrawn ? DateTimeOffset.UtcNow : null
        };

        Assert.Equal(expected, PostComments.IsCommentable(post));
    }

    [Fact]
    public async Task Comments_endpoints_require_session_and_csrf_and_set_no_store()
    {
        await using var host = new CommentsTestHost();
        using var client = host.CreateHttpsClient();
        var postId = host.MomentPostId.ToString("N");

        using var anonList = await client.GetAsync($"/posts/{postId}/comments");
        Assert.Equal(HttpStatusCode.Unauthorized, anonList.StatusCode);
        Assert.Equal("no-store", anonList.Headers.CacheControl?.ToString());

        using var anonCreate = await client.PostAsJsonAsync($"/posts/{postId}/comments", new { text = "Hello" });
        Assert.Equal(HttpStatusCode.Unauthorized, anonCreate.StatusCode);

        using var missingCsrf = new HttpRequestMessage(HttpMethod.Post, $"/posts/{postId}/comments")
        {
            Content = JsonContent.Create(new { text = "Hello" })
        };
        missingCsrf.Headers.Add("Cookie", $"session_id={AuthorSession}");
        using var missingCsrfRes = await client.SendAsync(missingCsrf);
        Assert.Equal(HttpStatusCode.Forbidden, missingCsrfRes.StatusCode);

        var csrf = await GetCsrfAsync(client);
        using var badOrigin = CreateMutation(
            HttpMethod.Post,
            $"/posts/{postId}/comments",
            AuthorSession,
            csrf,
            new { text = "Hello" },
            origin: "https://evil.example");
        using var badOriginRes = await client.SendAsync(badOrigin);
        Assert.Equal(HttpStatusCode.Forbidden, badOriginRes.StatusCode);
    }

    [Fact]
    public async Task Members_can_comment_on_moments_and_approved_promotions_only()
    {
        await using var host = new CommentsTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);

        // Moment post: allowed
        using var momentReq = CreateMutation(
            HttpMethod.Post,
            $"/posts/{host.MomentPostId:N}/comments",
            AuthorSession,
            csrf,
            new { text = "  Great spot!  " });
        using var momentRes = await client.SendAsync(momentReq);
        Assert.Equal(HttpStatusCode.Created, momentRes.StatusCode);
        Assert.Equal("no-store", momentRes.Headers.CacheControl?.ToString());
        using var momentBody = JsonDocument.Parse(await momentRes.Content.ReadAsStringAsync());
        Assert.Equal("Great spot!", momentBody.RootElement.GetProperty("text").GetString());
        Assert.True(momentBody.RootElement.GetProperty("canDelete").GetBoolean());

        // Approved promotion: allowed
        using var promoReq = CreateMutation(
            HttpMethod.Post,
            $"/posts/{host.ApprovedPromoId:N}/comments",
            OtherSession,
            csrf,
            new { text = "Thanks for the offer!" });
        using var promoRes = await client.SendAsync(promoReq);
        Assert.Equal(HttpStatusCode.Created, promoRes.StatusCode);

        // Pending / rejected / withdrawn promotions: 404
        foreach (var blockedId in new[] { host.PendingPromoId, host.RejectedPromoId, host.WithdrawnPromoId })
        {
            using var blockedPost = CreateMutation(
                HttpMethod.Post,
                $"/posts/{blockedId:N}/comments",
                AuthorSession,
                csrf,
                new { text = "Should not succeed." });
            using var blockedPostRes = await client.SendAsync(blockedPost);
            Assert.Equal(HttpStatusCode.NotFound, blockedPostRes.StatusCode);

            using var blockedList = new HttpRequestMessage(HttpMethod.Get, $"/posts/{blockedId:N}/comments");
            blockedList.Headers.Add("Cookie", $"session_id={AuthorSession}");
            using var blockedListRes = await client.SendAsync(blockedList);
            Assert.Equal(HttpStatusCode.NotFound, blockedListRes.StatusCode);
        }
    }

    [Fact]
    public async Task Comments_validate_text_pagination_rate_limit_and_delete_ownership()
    {
        await using var host = new CommentsTestHost();
        using var client = host.CreateHttpsClient();
        var csrf = await GetCsrfAsync(client);

        using var badLimit = new HttpRequestMessage(HttpMethod.Get, $"/posts/{host.MomentPostId:N}/comments?limit=100");
        badLimit.Headers.Add("Cookie", $"session_id={AuthorSession}");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(badLimit)).StatusCode);

        using var blank = CreateMutation(HttpMethod.Post, $"/posts/{host.MomentPostId:N}/comments", AuthorSession, csrf, new { text = "   " });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await client.SendAsync(blank)).StatusCode);

        using var overlong = CreateMutation(HttpMethod.Post, $"/posts/{host.MomentPostId:N}/comments", AuthorSession, csrf, new { text = new string('a', 1001) });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await client.SendAsync(overlong)).StatusCode);

        using var created = CreateMutation(HttpMethod.Post, $"/posts/{host.MomentPostId:N}/comments", AuthorSession, csrf, new { text = "Owned comment" });
        using var createdRes = await client.SendAsync(created);
        using var createdJson = JsonDocument.Parse(await createdRes.Content.ReadAsStringAsync());
        var commentId = createdJson.RootElement.GetProperty("commentId").GetString()!;

        using var otherDelete = CreateMutation(HttpMethod.Delete, $"/comments/{commentId}", OtherSession, csrf, body: null);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(otherDelete)).StatusCode);

        using var ownerDelete = CreateMutation(HttpMethod.Delete, $"/comments/{commentId}", AuthorSession, csrf, body: null);
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(ownerDelete)).StatusCode);

        host.Comments.NextCreateFailure = 429;
        using var rateLimited = CreateMutation(HttpMethod.Post, $"/posts/{host.MomentPostId:N}/comments", AuthorSession, csrf, new { text = "Too fast" });
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.SendAsync(rateLimited)).StatusCode);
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

    private sealed class CommentsTestHost : WebApplicationFactory<Program>
    {
        public Guid MomentPostId { get; } = Guid.NewGuid();
        public Guid ApprovedPromoId { get; } = Guid.NewGuid();
        public Guid PendingPromoId { get; } = Guid.NewGuid();
        public Guid RejectedPromoId { get; } = Guid.NewGuid();
        public Guid WithdrawnPromoId { get; } = Guid.NewGuid();
        public FakePostComments Comments { get; }

        public CommentsTestHost()
        {
            Comments = new FakePostComments(MomentPostId, ApprovedPromoId);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, configuration) =>
            {
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Auth:FrontendOrigin"] = FrontendOrigin
                });
            });
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IAuthService>();
                services.AddSingleton<IAuthService, FakeAuthService>();
                services.RemoveAll<IPostComments>();
                services.AddSingleton<IPostComments>(Comments);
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
                AuthorSession => AuthorAccountId,
                OtherSession => OtherAccountId,
                _ => null
            });

        public Task<AuthResult> RegisterAsync(CreateAccountRequest request, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<AuthResult> SignInAsync(SignInRequest request, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<bool> RevokeSessionAsync(string? sessionId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class FakePostComments(params Guid[] allowedPosts) : IPostComments
    {
        private readonly HashSet<Guid> _allowed = [.. allowedPosts];
        private readonly List<(Guid PostId, Guid OwnerId, CommentResponse Response)> _items = [];
        public int NextCreateFailure { get; set; }

        public Task<(CommentPageResponse? Page, int FailureStatus)> ListAsync(
            Guid accountId, Guid postId, string? cursor, int limit, CancellationToken cancellationToken)
        {
            if (!_allowed.Contains(postId))
                return Task.FromResult<(CommentPageResponse?, int)>((null, 404));
            var list = _items
                .Where(x => x.PostId == postId)
                .Select(x => x.Response with { CanDelete = x.OwnerId == accountId })
                .Take(limit)
                .ToList();
            return Task.FromResult<(CommentPageResponse?, int)>((new CommentPageResponse(list, null), 0));
        }

        public Task<(CommentResponse? Comment, int FailureStatus)> CreateAsync(
            Guid accountId, Guid postId, string text, CancellationToken cancellationToken)
        {
            if (NextCreateFailure != 0)
            {
                var status = NextCreateFailure;
                NextCreateFailure = 0;
                return Task.FromResult<(CommentResponse?, int)>((null, status));
            }
            if (!_allowed.Contains(postId))
                return Task.FromResult<(CommentResponse?, int)>((null, 404));

            var response = new CommentResponse(
                Guid.NewGuid().ToString("N"),
                accountId == AuthorAccountId ? "Author" : "Other",
                text,
                DateTimeOffset.UtcNow,
                CanDelete: true);
            _items.Add((postId, accountId, response));
            return Task.FromResult<(CommentResponse?, int)>((response, 0));
        }

        public Task<int> DeleteAsync(Guid accountId, Guid commentId, CancellationToken cancellationToken)
        {
            var id = commentId.ToString("N");
            var idx = _items.FindIndex(x => x.Response.CommentId == id);
            if (idx < 0) return Task.FromResult(404);
            if (_items[idx].OwnerId != accountId) return Task.FromResult(403);
            _items.RemoveAt(idx);
            return Task.FromResult(0);
        }
    }
}
