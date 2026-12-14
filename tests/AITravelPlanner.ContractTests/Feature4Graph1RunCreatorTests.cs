using System.Data.Common;
using System.Text.Json;
using AITravelPlanner.Application.Graph1;
using AITravelPlanner.Application.Mcp;
using AITravelPlanner.Infrastructure.Graph1;
using AITravelPlanner.Infrastructure.Places;
using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;

namespace AITravelPlanner.ContractTests;

public sealed class Feature4Graph1RunCreatorTests(Graph1PostgresFixture fixture)
    : IClassFixture<Graph1PostgresFixture>
{
    private static readonly string[] History = ["history"];

    [Fact]
    public async Task Creation_persists_frozen_context_and_outbox_then_replays_or_rejects_changed_request()
    {
        var key = Guid.NewGuid();
        var request = Request(key);
        await using var dbContext = fixture.CreateDbContext();
        var creator = CreateCreator(dbContext);

        var created = await creator.CreateAsync(fixture.AccountId, fixture.SessionId, request, CancellationToken.None);

        Assert.True(created.IsSuccess);
        Assert.Equal(Graph1CreationDisposition.Created, created.Value.Disposition);
        await using var verify = fixture.CreateDbContext();
        var stored = await verify.PlanningSessions.AsNoTracking()
            .Include(session => session.Members)
            .Include(session => session.AgentRun)
            .SingleAsync(session => session.OwnerAccountId == fixture.AccountId && session.ClientSubmissionId == key);
        Assert.Equal(fixture.GroupId, stored.GroupId);
        Assert.Equal(1_000_000, stored.TotalBudgetVnd);
        var member = Assert.Single(stored.Members);
        Assert.Equal(500_000, member.CapVnd);
        Assert.Equal(History, member.ProfileSnapshot.GetProperty("interests")
            .EnumerateArray().Select(value => value.GetString()));
        Assert.Equal(0, member.ProfileSnapshot.GetProperty("visitedPlaceIds").GetArrayLength());
        Assert.Equal(created.Value.RunId, stored.AgentRun!.RunId);
        var runIdText = created.Value.RunId.ToString("D");
        var command = await verify.OutboxMessages.AsNoTracking().SingleAsync(message =>
            message.Type.Contains(nameof(PlanningRequestedIntegrationEvent))
            && message.PayLoad.Contains(runIdText));
        var payload = JsonSerializer.Deserialize<PlanningRequestedIntegrationEvent>(command.PayLoad);
        Assert.NotNull(payload);
        Assert.Equal(created.Value.RunId, payload.RunId);
        Assert.Equal(1, payload.SchemaVersion);
        Assert.NotEqual(Guid.Empty, payload.CorrelationId);

        var replay = await creator.CreateAsync(fixture.AccountId, fixture.SessionId, request, CancellationToken.None);
        Assert.True(replay.IsSuccess);
        Assert.Equal(Graph1CreationDisposition.InProgressReplay, replay.Value.Disposition);
        Assert.Equal(created.Value.RunId, replay.Value.RunId);

        var changed = await creator.CreateAsync(
            fixture.AccountId, fixture.SessionId, request with { DailyEnd = new TimeOnly(20, 0) }, CancellationToken.None);
        Assert.True(changed.IsFailure);
        Assert.Equal("https://ai-travel.example/problems/idempotency-key-reused", changed.Error.Code);

        var storedRun = await verify.AgentRuns.SingleAsync(run => run.RunId == created.Value.RunId);
        storedRun.Status = "failed";
        storedRun.FailureCode = "worker-interrupted";
        await verify.SaveChangesAsync();
        var terminal = await creator.CreateAsync(fixture.AccountId, fixture.SessionId, request, CancellationToken.None);
        Assert.True(terminal.IsSuccess);
        Assert.Equal(Graph1CreationDisposition.TerminalReplay, terminal.Value.Disposition);
        Assert.Equal(created.Value.RunId, terminal.Value.RunId);
    }

    [Fact]
    public async Task Concurrent_same_key_produces_one_run_and_one_command()
    {
        var key = Guid.NewGuid();
        await using var firstDb = fixture.CreateDbContext();
        await using var secondDb = fixture.CreateDbContext();
        var request = Request(key);
        var results = await Task.WhenAll(
            CreateCreator(firstDb).CreateAsync(fixture.AccountId, fixture.SessionId, request, CancellationToken.None),
            CreateCreator(secondDb).CreateAsync(fixture.AccountId, fixture.SessionId, request, CancellationToken.None));

        Assert.All(results, result => Assert.True(result.IsSuccess));
        Assert.Single(results, result => result.Value.Disposition == Graph1CreationDisposition.Created);
        Assert.Single(results, result => result.Value.Disposition == Graph1CreationDisposition.InProgressReplay);
        Assert.Equal(results[0].Value.RunId, results[1].Value.RunId);
        await using var verify = fixture.CreateDbContext();
        Assert.Equal(1, await verify.PlanningSessions.CountAsync(session =>
            session.OwnerAccountId == fixture.AccountId && session.ClientSubmissionId == key));
    }

    [Fact]
    public async Task Membership_insert_after_snapshot_cannot_create_a_run_with_stale_members()
    {
        var key = Guid.NewGuid();
        var otherId = Guid.NewGuid();
        await using var writer = fixture.CreateDbContext();
        writer.Users.Add(new User
        {
            Id = otherId,
            UserName = $"graph1-{otherId:N}",
            NormalizedUserName = $"GRAPH1-{otherId:N}",
            Email = $"{otherId:N}@example.test",
            NormalizedEmail = $"{otherId:N}@EXAMPLE.TEST",
            PasswordHash = "synthetic-fixture-not-a-login",
            DisplayName = "Synthetic member"
        });
        await writer.SaveChangesAsync();
        var interceptor = new GroupLockBarrier();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(writer.Database.GetConnectionString())
            .AddInterceptors(interceptor)
            .Options;
        await using var creatorDb = new AppDbContext(options, writer.Configuration);
        var createTask = CreateCreator(creatorDb).CreateAsync(
            fixture.AccountId, fixture.SessionId, Request(key), CancellationToken.None);

        try
        {
            await interceptor.BeforeLock.Task.WaitAsync(TimeSpan.FromSeconds(10));
            writer.GroupMemberships.Add(new GroupMembership
            {
                GroupId = fixture.GroupId,
                AccountId = otherId,
                CapVnd = 100
            });
            await writer.SaveChangesAsync();
            interceptor.Continue.TrySetResult();

            var result = await createTask;
            Assert.True(result.IsSuccess);
            await using var verify = fixture.CreateDbContext();
            var stored = await verify.PlanningSessions.AsNoTracking()
                .Include(session => session.Members)
                .SingleAsync(session =>
                    session.OwnerAccountId == fixture.AccountId && session.ClientSubmissionId == key);
            Assert.Contains(stored.Members, member => member.AccountId == otherId);
        }
        finally
        {
            interceptor.Continue.TrySetResult();
            var createdSession = await writer.PlanningSessions
                .Include(item => item.Members)
                .Include(item => item.AgentRun)
                .SingleOrDefaultAsync(item => item.OwnerAccountId == fixture.AccountId && item.ClientSubmissionId == key);
            if (createdSession is not null)
            {
                if (createdSession.AgentRun is not null)
                {
                    var runIdText = createdSession.AgentRun.RunId.ToString("D");
                    var commands = await writer.OutboxMessages
                        .Where(item => item.PayLoad.Contains(runIdText)).ToArrayAsync();
                    writer.OutboxMessages.RemoveRange(commands);
                    writer.AgentRuns.Remove(createdSession.AgentRun);
                }

                writer.PlanningMembers.RemoveRange(createdSession.Members);
                writer.PlanningSessions.Remove(createdSession);
                await writer.SaveChangesAsync();
            }
            var member = await writer.GroupMemberships.SingleOrDefaultAsync(item =>
                item.GroupId == fixture.GroupId && item.AccountId == otherId);
            if (member is not null)
                writer.GroupMemberships.Remove(member);
            var user = await writer.Users.SingleAsync(item => item.Id == otherId);
            writer.Users.Remove(user);
            await writer.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task Outbox_insert_failure_rolls_back_the_run_and_context()
    {
        var key = Guid.NewGuid();
        await using var dbContext = fixture.CreateDbContext();
        await dbContext.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION graph1_creator_test_reject_outbox() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION 'synthetic outbox failure';
            END;
            $$;
            CREATE TRIGGER graph1_creator_test_reject_outbox BEFORE INSERT ON "OutboxMessages"
                FOR EACH ROW EXECUTE FUNCTION graph1_creator_test_reject_outbox();
            """);

        try
        {
            await Assert.ThrowsAsync<DbUpdateException>(() =>
                CreateCreator(dbContext).CreateAsync(
                    fixture.AccountId, fixture.SessionId, Request(key), CancellationToken.None));
            await using var verify = fixture.CreateDbContext();
            Assert.False(await verify.PlanningSessions.AnyAsync(session =>
                session.OwnerAccountId == fixture.AccountId && session.ClientSubmissionId == key));
        }
        finally
        {
            await dbContext.Database.ExecuteSqlRawAsync("""
                DROP TRIGGER graph1_creator_test_reject_outbox ON "OutboxMessages";
                DROP FUNCTION graph1_creator_test_reject_outbox();
                """);
        }
    }

    [Fact]
    public async Task Replay_uses_original_group_and_rechecks_its_membership()
    {
        await using var dbContext = fixture.CreateDbContext();
        var creator = CreateCreator(dbContext);
        var request = Request(Guid.NewGuid());
        var created = await creator.CreateAsync(fixture.AccountId, fixture.SessionId, request, CancellationToken.None);
        Assert.True(created.IsSuccess);
        await using var writer = fixture.CreateDbContext();
        var loginSession = await writer.Sessions.SingleAsync(item => item.Id == fixture.SessionId);
        var originalMembership = await writer.GroupMemberships.SingleAsync(item =>
            item.GroupId == fixture.GroupId && item.AccountId == fixture.AccountId);
        var otherId = Guid.NewGuid();

        try
        {
            loginSession.ActiveGroupId = null;
            await writer.SaveChangesAsync();
            var replay = await creator.CreateAsync(fixture.AccountId, fixture.SessionId, request, CancellationToken.None);
            Assert.True(replay.IsSuccess);
            Assert.Equal(Graph1CreationDisposition.InProgressReplay, replay.Value.Disposition);

            writer.Users.Add(new User
            {
                Id = otherId,
                UserName = $"graph1-{otherId:N}",
                NormalizedUserName = $"GRAPH1-{otherId:N}",
                Email = $"{otherId:N}@example.test",
                NormalizedEmail = $"{otherId:N}@EXAMPLE.TEST",
                PasswordHash = "synthetic-fixture-not-a-login",
                DisplayName = "Synthetic member"
            });
            writer.GroupMemberships.Add(new GroupMembership
            {
                GroupId = fixture.GroupId,
                AccountId = otherId,
                CapVnd = 100
            });
            await writer.SaveChangesAsync();
            var changed = await creator.CreateAsync(fixture.AccountId, fixture.SessionId, request, CancellationToken.None);
            Assert.True(changed.IsFailure);
            Assert.Equal("https://ai-travel.example/problems/planning-context-changed", changed.Error.Code);

            var otherMembership = await writer.GroupMemberships.SingleAsync(item =>
                item.GroupId == fixture.GroupId && item.AccountId == otherId);
            writer.GroupMemberships.Remove(otherMembership);
            writer.GroupMemberships.Remove(originalMembership);
            await writer.SaveChangesAsync();
            var removed = await creator.CreateAsync(fixture.AccountId, fixture.SessionId, request, CancellationToken.None);
            Assert.True(removed.IsFailure);
            Assert.Equal("https://ai-travel.example/problems/group-membership-required", removed.Error.Code);
        }
        finally
        {
            loginSession.ActiveGroupId = fixture.GroupId;
            if (!await writer.GroupMemberships.AnyAsync(item =>
                item.GroupId == fixture.GroupId && item.AccountId == fixture.AccountId))
            {
                writer.GroupMemberships.Add(new GroupMembership
                {
                    GroupId = fixture.GroupId,
                    AccountId = fixture.AccountId,
                    CapVnd = originalMembership.CapVnd,
                    JoinedAt = originalMembership.JoinedAt
                });
            }

            var otherMembership = await writer.GroupMemberships.SingleOrDefaultAsync(item =>
                item.GroupId == fixture.GroupId && item.AccountId == otherId);
            if (otherMembership is not null)
                writer.GroupMemberships.Remove(otherMembership);
            var otherUser = await writer.Users.SingleOrDefaultAsync(item => item.Id == otherId);
            if (otherUser is not null)
                writer.Users.Remove(otherUser);
            await writer.SaveChangesAsync();
        }
    }

    private static Graph1CreateRequest Request(Guid key)
        => new(key, [new DateOnly(2026, 12, 20)], new TimeOnly(9, 0), new TimeOnly(21, 0), "p001");

    private static Graph1RunCreator CreateCreator(AppDbContext dbContext)
    {
        var matrix = new TravelMatrixReader(Options.Create(new McpToolOptions()), new TestEnvironment());
        return new Graph1RunCreator(
            dbContext,
            new Graph1ActiveGroupReader(dbContext),
            new Graph1StartingPlaceValidator(dbContext, matrix));
    }

    private sealed class TestEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "Graph1Tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = string.Empty;
        public string EnvironmentName { get; set; } = "Testing";
        public string ContentRootPath { get; set; } = string.Empty;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class GroupLockBarrier : DbCommandInterceptor
    {
        public TaskCompletionSource BeforeLock { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Continue { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("SELECT * FROM groups", StringComparison.Ordinal)
                && command.CommandText.Contains("FOR UPDATE", StringComparison.Ordinal))
            {
                BeforeLock.TrySetResult();
                await Continue.Task.WaitAsync(cancellationToken);
            }

            return result;
        }
    }
}
