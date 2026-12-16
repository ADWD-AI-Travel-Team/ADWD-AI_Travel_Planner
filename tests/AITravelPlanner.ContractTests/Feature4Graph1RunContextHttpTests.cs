using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Domain.Entities;
using AITravelPlanner.Application.Graph1;
using AITravelPlanner.Infrastructure.Graph1;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace AITravelPlanner.ContractTests;

public sealed class Feature4Graph1RunContextHttpTests(Graph1PostgresFixture fixture)
    : IClassFixture<Graph1PostgresFixture>
{
    private const string WorkerSecret = "synthetic-graph1-worker-secret";
    private const string Capability = "synthetic-graph1-run-capability";
    private static readonly string[] PlanningDates = ["2026-12-20"];
    private static readonly string[] History = ["history"];
    private static readonly string[] SelectedPlaces = ["p001", "p002"];
    private static readonly string[] PinnedPlaces = ["p001"];

    [Fact]
    public async Task Claim_is_exclusive_and_issues_a_capability_for_the_created_run()
    {
        await using var initial = fixture.CreateDbContext();
        await using var host = new ContextTestHost(initial.Database.GetConnectionString()!);
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        await using var scope = host.Services.CreateAsyncScope();
        var creator = scope.ServiceProvider.GetRequiredService<IGraph1RunCreator>();
        var input = new Graph1CreateRequest(Guid.NewGuid(), [new DateOnly(2026, 12, 20)],
            new TimeOnly(9, 0), new TimeOnly(21, 0), "p001");
        var created = await creator.CreateAsync(fixture.AccountId, fixture.SessionId, input, CancellationToken.None);
        Assert.True(created.IsSuccess);
        var intent = await initial.Graph1DispatchIntents.AsNoTracking()
            .SingleAsync(item => item.RunId == created.Value.RunId);

        using var first = CreateClaimRequest(created.Value.RunId, intent.CommandId);
        using var second = CreateClaimRequest(created.Value.RunId, intent.CommandId);
        var responses = await Task.WhenAll(client.SendAsync(first), client.SendAsync(second));
        using var success = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        using var conflict = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        using var claim = JsonDocument.Parse(await success.Content.ReadAsStringAsync());
        var token = claim.RootElement.GetProperty("capability").GetString();
        Assert.False(string.IsNullOrWhiteSpace(token));
        Assert.Equal("1", claim.RootElement.GetProperty("fencingToken").GetString());
        Assert.NotEqual(Guid.Empty, claim.RootElement.GetProperty("leaseId").GetGuid());
        Assert.True(claim.RootElement.GetProperty("expiresAt").GetDateTimeOffset() > DateTimeOffset.UtcNow);
        var storedRun = await initial.AgentRuns.AsNoTracking().SingleAsync(item => item.RunId == created.Value.RunId);
        Assert.Equal(SHA256.HashData(Encoding.UTF8.GetBytes(token!)), storedRun.WorkerCapabilityHash);

        using var contextRequest = CreateRequest(created.Value.RunId, WorkerSecret, token);
        using var contextResponse = await client.SendAsync(contextRequest);
        Assert.Equal(HttpStatusCode.OK, contextResponse.StatusCode);
        Assert.True(contextResponse.Headers.CacheControl?.NoStore);

        var leaseId = claim.RootElement.GetProperty("leaseId").GetGuid();
        using (var staleRenewal = CreateRenewalRequest(created.Value.RunId, leaseId, 2, token!))
        using (var response = await client.SendAsync(staleRenewal))
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using (var renewal = CreateRenewalRequest(created.Value.RunId, leaseId, 1, token!))
        using (var response = await client.SendAsync(renewal))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.True(body.RootElement.GetProperty("expiresAt").GetDateTimeOffset()
                >= claim.RootElement.GetProperty("expiresAt").GetDateTimeOffset());
        }
        var repairAttempt = Guid.NewGuid();
        foreach (var attemptId in new[] { repairAttempt, repairAttempt, Guid.NewGuid() })
        {
            using var repair = CreateRepairRequest(created.Value.RunId, leaseId, token!, attemptId);
            using var response = await client.SendAsync(repair);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal(attemptId == repairAttempt ? 1 : 2, body.RootElement.GetProperty("repairRound").GetInt32());
        }
        using (var overLimitRepair = CreateRepairRequest(created.Value.RunId, leaseId, token!, Guid.NewGuid()))
        using (var response = await client.SendAsync(overLimitRepair))
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using (var invalid = CreateToolRequest(created.Value.RunId, leaseId, 1, "wrong", new { member = "group" }))
        using (var response = await client.SendAsync(invalid))
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        using (var stale = CreateToolRequest(created.Value.RunId, leaseId, 2, token!, new { member = "group" }))
        using (var response = await client.SendAsync(stale))
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        Assert.Equal(0, await initial.AgentRuns.AsNoTracking().Where(item => item.RunId == created.Value.RunId)
            .Select(item => item.ToolCallCount).SingleAsync());

        using (var malformed = CreateToolRequest(created.Value.RunId, leaseId, 1, token!, new { }))
        using (var response = await client.SendAsync(malformed))
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using (var valid = CreateToolRequest(created.Value.RunId, leaseId, 1, token!, new { member = "group" }))
        using (var response = await client.SendAsync(valid))
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        Assert.Equal(2, await initial.AgentRuns.AsNoTracking().Where(item => item.RunId == created.Value.RunId)
            .Select(item => item.ToolCallCount).SingleAsync());

        using (var search = CreateToolRequest(created.Value.RunId, leaseId, 1, token!, new { }, "search_places"))
        using (var response = await client.SendAsync(search))
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var candidates = Enumerable.Range(1, 8).Select(i => new
        {
            placeId = $"p{i:000}",
            scores = new[] { new { travelerAlias = "traveler-1", score = 8, reason = "Matches history." } }
        }).ToArray();
        var proposal = new
        {
            candidates,
            dayFramework = new[]
            {
                new { date = "2026-12-20", morning = new[] { "p001" }, afternoon = Array.Empty<string>(), evening = Array.Empty<string>() }
            }
        };
        using (var staleProposal = CreateProposalRequest(created.Value.RunId, leaseId, 2, token!, proposal))
        using (var response = await client.SendAsync(staleProposal))
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        using (var invalidProposal = CreateProposalRequest(created.Value.RunId, leaseId, 1, token!, new { candidates }))
        using (var response = await client.SendAsync(invalidProposal))
            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);

        Guid proposalVersion;
        using (var validProposal = CreateProposalRequest(created.Value.RunId, leaseId, 1, token!, proposal))
        using (var response = await client.SendAsync(validProposal))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            proposalVersion = body.RootElement.GetProperty("proposalVersion").GetGuid();
            Assert.Equal(proposalVersion, await initial.AgentRuns.AsNoTracking()
                .Where(item => item.RunId == created.Value.RunId)
                .Select(item => item.CandidateProposalVersion).SingleAsync());
        }

        using (var menu = CreateToolRequest(created.Value.RunId, leaseId, 1, token!,
                   new { place = "candidate-shortlist" }, "get_menu"))
        using (var response = await client.SendAsync(menu))
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        await initial.AgentRuns.Where(item => item.RunId == created.Value.RunId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.ToolCallCount, 11));
        using var lastSlot = CreateToolRequest(created.Value.RunId, leaseId, 1, token!, new { member = "group" });
        using var overLimit = CreateToolRequest(created.Value.RunId, leaseId, 1, token!, new { member = "group" });
        var toolResponses = await Task.WhenAll(client.SendAsync(lastSlot), client.SendAsync(overLimit));
        try
        {
            Assert.Single(toolResponses, response => response.StatusCode == HttpStatusCode.OK);
            Assert.Single(toolResponses, response => response.StatusCode == HttpStatusCode.TooManyRequests);
        }
        finally
        {
            foreach (var response in toolResponses)
                response.Dispose();
        }
        Assert.Equal(12, await initial.AgentRuns.AsNoTracking().Where(item => item.RunId == created.Value.RunId)
            .Select(item => item.ToolCallCount).SingleAsync());

        using (var completion = CreateCompletionRequest(created.Value.RunId, leaseId, 1, token!, proposalVersion))
        using (var response = await client.SendAsync(completion))
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using (var retry = CreateCompletionRequest(created.Value.RunId, leaseId, 1, token!, proposalVersion))
        using (var response = await client.SendAsync(retry))
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var completedRun = await initial.AgentRuns.AsNoTracking().SingleAsync(item => item.RunId == created.Value.RunId);
        Assert.Equal("awaiting_candidate_confirmation", completedRun.Status);
        Assert.NotNull(completedRun.CandidateCatalogSnapshot);
        Assert.NotNull(completedRun.CandidateMenuSnapshot);

        using var publicClient = fixture.CreateClient();
        using (var read = new HttpRequestMessage(HttpMethod.Get, $"/agent/runs/{created.Value.RunId:D}"))
        {
            read.Headers.Add("Cookie", fixture.SessionCookie);
            using var response = await publicClient.SendAsync(read);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal(8, body.RootElement.GetProperty("candidates").GetArrayLength());
        }

        using var csrfRequest = new HttpRequestMessage(HttpMethod.Get, "/auth/csrf");
        csrfRequest.Headers.Add("Cookie", fixture.SessionCookie);
        using var csrfResponse = await publicClient.SendAsync(csrfRequest);
        Assert.Equal(HttpStatusCode.OK, csrfResponse.StatusCode);
        using var csrf = JsonDocument.Parse(await csrfResponse.Content.ReadAsStringAsync());
        var csrfToken = csrf.RootElement.GetProperty("requestToken").GetString()!;
        var cookies = csrfResponse.Headers.GetValues("Set-Cookie").Select(value => value.Split(';', 2)[0])
            .Append(fixture.SessionCookie);
        var cookieHeader = string.Join("; ", cookies);
        using (var confirmation = CreateConfirmationRequest(created.Value.RunId, csrfToken, cookieHeader))
        using (var response = await publicClient.SendAsync(confirmation))
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using (var duplicate = CreateConfirmationRequest(created.Value.RunId, csrfToken, cookieHeader))
        using (var response = await publicClient.SendAsync(duplicate))
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var confirmed = await initial.AgentRuns.AsNoTracking().SingleAsync(item => item.RunId == created.Value.RunId);
        Assert.Equal("candidates_confirmed", confirmed.Status);
        Assert.Equal("p001", confirmed.ConfirmedSelection!.Value.GetProperty("selectedPlaceIds")[0].GetString());
    }

    [Fact]
    public async Task Context_requires_worker_secret_and_matching_current_run_capability()
    {
        await using var dbContext = fixture.CreateDbContext();
        var session = new PlanningSession
        {
            OwnerAccountId = fixture.AccountId,
            GroupId = fixture.GroupId,
            ClientSubmissionId = Guid.NewGuid(),
            CreationFingerprint = "synthetic",
            Dates = JsonSerializer.SerializeToElement(PlanningDates),
            DailyStart = new TimeOnly(9, 0),
            DailyEnd = new TimeOnly(21, 0),
            StartingPlaceId = "p001",
            TotalBudgetVnd = 1_000_000
        };
        session.Members.Add(new PlanningMember
        {
            PlanningSessionId = session.PlanningSessionId,
            AccountId = fixture.AccountId,
            TravelerAlias = "traveler-1",
            CapVnd = 500_000,
            ProfileSnapshot = JsonSerializer.SerializeToElement(new { interests = History, visitedPlaceIds = Array.Empty<string>() })
        });
        var run = new AgentRun
        {
            PlanningSessionId = session.PlanningSessionId,
            WorkerLeaseId = Guid.NewGuid(),
            WorkerFencingToken = 1,
            WorkerCapabilityHash = SHA256.HashData(Encoding.UTF8.GetBytes(Capability)),
            WorkerLeaseExpiresAt = DateTimeOffset.UtcNow.AddMinutes(5)
        };
        dbContext.PlanningSessions.Add(session);
        dbContext.AgentRuns.Add(run);
        await dbContext.SaveChangesAsync();

        await using var host = new ContextTestHost(dbContext.Database.GetConnectionString()!);
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        await AssertProblemAsync(client, run.RunId, null, Capability, HttpStatusCode.Unauthorized, "service-unauthenticated");
        await AssertProblemAsync(client, run.RunId, "synthetic-distinct-mcp-secret", Capability,
            HttpStatusCode.Unauthorized, "service-unauthenticated");
        await AssertProblemAsync(client, run.RunId, WorkerSecret, null, HttpStatusCode.Forbidden, "run-capability-invalid");
        await AssertProblemAsync(client, run.RunId, WorkerSecret, "wrong", HttpStatusCode.Forbidden, "run-capability-invalid");
        await AssertProblemAsync(client, Guid.NewGuid(), WorkerSecret, Capability, HttpStatusCode.Forbidden, "run-capability-invalid");

        using (var openApi = await client.GetAsync("/openapi/v1.json"))
        {
            Assert.Equal(HttpStatusCode.OK, openApi.StatusCode);
            using var document = JsonDocument.Parse(await openApi.Content.ReadAsStringAsync());
            Assert.True(document.RootElement.GetProperty("paths")
                .TryGetProperty("/internal/agent/runs/{runId}/context", out _));
        }

        using (var request = CreateRequest(run.RunId, WorkerSecret, Capability))
        using (var response = await client.SendAsync(request))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal(2, json.RootElement.EnumerateObject().Count());
            Assert.Equal("2026-12-20", json.RootElement.GetProperty("dates")[0].GetString());
            Assert.Equal("09:00", json.RootElement.GetProperty("dailyWindow").GetProperty("startTime").GetString());
            Assert.Equal("21:00", json.RootElement.GetProperty("dailyWindow").GetProperty("endTime").GetString());
        }

        run.WorkerLeaseExpiresAt = DateTimeOffset.UtcNow.AddSeconds(-1);
        await dbContext.SaveChangesAsync();
        await AssertProblemAsync(client, run.RunId, WorkerSecret, Capability, HttpStatusCode.Conflict, "lease-not-current");

        run.WorkerLeaseExpiresAt = DateTimeOffset.UtcNow.AddMinutes(5);
        await dbContext.SaveChangesAsync();
        await using var writer = fixture.CreateDbContext();
        var ownerMembership = await writer.GroupMemberships.SingleAsync(item =>
            item.GroupId == fixture.GroupId && item.AccountId == fixture.AccountId);
        try
        {
            writer.GroupMemberships.Remove(ownerMembership);
            await writer.SaveChangesAsync();
            await AssertProblemAsync(client, run.RunId, WorkerSecret, Capability,
                HttpStatusCode.Forbidden, "group-membership-required");
        }
        finally
        {
            writer.GroupMemberships.Add(new GroupMembership
            {
                GroupId = fixture.GroupId,
                AccountId = fixture.AccountId,
                CapVnd = ownerMembership.CapVnd,
                JoinedAt = ownerMembership.JoinedAt
            });
            await writer.SaveChangesAsync();
        }
        using (var invalidFailure = CreateFailureRequest(run.RunId, run.WorkerLeaseId!.Value, Capability, "raw exception"))
        using (var response = await client.SendAsync(invalidFailure))
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using (var failure = CreateFailureRequest(run.RunId, run.WorkerLeaseId!.Value, Capability, "provider-unavailable"))
        using (var response = await client.SendAsync(failure))
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var failed = await writer.AgentRuns.AsNoTracking().SingleAsync(item => item.RunId == run.RunId);
        Assert.Equal("failed", failed.Status);
        Assert.Equal("provider-unavailable", failed.FailureCode);
    }

    [Fact]
    public async Task Warning_records_a_partial_result_instead_of_failing_the_run()
    {
        await using var dbContext = fixture.CreateDbContext();
        var session = new PlanningSession
        {
            OwnerAccountId = fixture.AccountId,
            GroupId = fixture.GroupId,
            ClientSubmissionId = Guid.NewGuid(),
            CreationFingerprint = "synthetic",
            Dates = JsonSerializer.SerializeToElement(PlanningDates),
            DailyStart = new TimeOnly(9, 0),
            DailyEnd = new TimeOnly(21, 0),
            StartingPlaceId = "p001",
            TotalBudgetVnd = 1_000_000
        };
        session.Members.Add(new PlanningMember
        {
            PlanningSessionId = session.PlanningSessionId,
            AccountId = fixture.AccountId,
            TravelerAlias = "traveler-1",
            CapVnd = 500_000,
            ProfileSnapshot = JsonSerializer.SerializeToElement(new { interests = History, visitedPlaceIds = Array.Empty<string>() })
        });
        var run = new AgentRun
        {
            PlanningSessionId = session.PlanningSessionId,
            WorkerLeaseId = Guid.NewGuid(),
            WorkerFencingToken = 1,
            WorkerCapabilityHash = SHA256.HashData(Encoding.UTF8.GetBytes(Capability)),
            WorkerLeaseExpiresAt = DateTimeOffset.UtcNow.AddMinutes(5)
        };
        dbContext.PlanningSessions.Add(session);
        dbContext.AgentRuns.Add(run);
        await dbContext.SaveChangesAsync();

        await using var host = new ContextTestHost(dbContext.Database.GetConnectionString()!);
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        using (var invalid = CreateWarningRequest(run.RunId, run.WorkerLeaseId!.Value, Capability, "raw exception"))
        using (var response = await client.SendAsync(invalid))
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using (var warning = CreateWarningRequest(run.RunId, run.WorkerLeaseId!.Value, Capability, "candidate-time-limit"))
        using (var response = await client.SendAsync(warning))
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        await using var reader = fixture.CreateDbContext();
        var limited = await reader.AgentRuns.AsNoTracking().SingleAsync(item => item.RunId == run.RunId);
        Assert.Equal("limit_reached", limited.Status);
        Assert.Equal("candidate-time-limit", limited.FailureCode);
    }

    private static async Task AssertProblemAsync(
        HttpClient client, Guid runId, string? secret, string? capability, HttpStatusCode status, string code)
    {
        using var request = CreateRequest(runId, secret, capability);
        using var response = await client.SendAsync(request);
        Assert.Equal(status, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(code, json.RootElement.GetProperty("code").GetString());
        if (status == HttpStatusCode.Unauthorized)
            Assert.NotEmpty(response.Headers.WwwAuthenticate);
    }

    [Fact]
    public async Task Public_create_completes_when_a_worker_stages_candidates_and_can_be_confirmed()
    {
        await using var db = fixture.CreateDbContext();
        await using var host = new ContextTestHost(db.Database.GetConnectionString()!);
        using var worker = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        using var client = fixture.CreateClient();
        using var csrfRequest = new HttpRequestMessage(HttpMethod.Get, "/auth/csrf");
        csrfRequest.Headers.Add("Cookie", fixture.SessionCookie);
        using var csrfResponse = await client.SendAsync(csrfRequest);
        Assert.Equal(HttpStatusCode.OK, csrfResponse.StatusCode);
        using var csrf = JsonDocument.Parse(await csrfResponse.Content.ReadAsStringAsync());
        var csrfToken = csrf.RootElement.GetProperty("requestToken").GetString()!;
        var cookies = string.Join("; ", csrfResponse.Headers.GetValues("Set-Cookie")
            .Select(value => value.Split(';', 2)[0]).Append(fixture.SessionCookie));
        var key = Guid.NewGuid();
        using var create = new HttpRequestMessage(HttpMethod.Post, "/agent/runs")
        {
            Content = JsonContent.Create(new
            {
                dates = PlanningDates,
                dailyWindow = new { startTime = "09:00", endTime = "21:00" },
                startingPlaceId = "p001"
            })
        };
        create.Headers.Add("Cookie", cookies);
        create.Headers.Add("Origin", "https://frontend.example");
        create.Headers.Add("X-CSRF-TOKEN", csrfToken);
        create.Headers.Add("Idempotency-Key", key.ToString("D"));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var createTask = client.SendAsync(create, cancellation.Token);
        Guid runId = Guid.Empty;
        try
        {
            while (runId == Guid.Empty)
            {
                cancellation.Token.ThrowIfCancellationRequested();
                runId = await db.PlanningSessions.AsNoTracking()
                    .Where(item => item.OwnerAccountId == fixture.AccountId && item.ClientSubmissionId == key)
                    .Select(item => item.AgentRun == null ? Guid.Empty : item.AgentRun.RunId)
                    .SingleOrDefaultAsync(cancellation.Token);
                if (runId == Guid.Empty)
                    await Task.Delay(25, cancellation.Token);
            }
            var intent = await db.Graph1DispatchIntents.AsNoTracking().SingleAsync(item => item.RunId == runId);
            using var claimRequest = CreateClaimRequest(runId, intent.CommandId);
            using var claimResponse = await worker.SendAsync(claimRequest, cancellation.Token);
            Assert.Equal(HttpStatusCode.OK, claimResponse.StatusCode);
            using var claim = JsonDocument.Parse(await claimResponse.Content.ReadAsStringAsync(cancellation.Token));
            var lease = claim.RootElement.GetProperty("leaseId").GetGuid();
            var capability = claim.RootElement.GetProperty("capability").GetString()!;

            foreach (var (tool, arguments) in new (string, object)[]
            {
                ("get_profile", new { member = "group" }),
                ("search_places", new { })
            })
            {
                using var call = CreateToolRequest(runId, lease, 1, capability, arguments, tool);
                using var response = await worker.SendAsync(call, cancellation.Token);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }
            var proposal = new
            {
                candidates = Enumerable.Range(1, 8).Select(i => new
                {
                    placeId = $"p{i:000}",
                    scores = new[] { new { travelerAlias = "traveler-1", score = 8, reason = "Matches history." } }
                }).ToArray(),
                dayFramework = new[]
                {
                    new { date = "2026-12-20", morning = new[] { "p001" }, afternoon = Array.Empty<string>(), evening = Array.Empty<string>() }
                }
            };
            using var proposalRequest = CreateProposalRequest(runId, lease, 1, capability, proposal);
            using var proposalResponse = await worker.SendAsync(proposalRequest, cancellation.Token);
            Assert.Equal(HttpStatusCode.OK, proposalResponse.StatusCode);
            using var proposalBody = JsonDocument.Parse(await proposalResponse.Content.ReadAsStringAsync(cancellation.Token));
            var version = proposalBody.RootElement.GetProperty("proposalVersion").GetGuid();
            using var menu = CreateToolRequest(runId, lease, 1, capability,
                new { place = "candidate-shortlist" }, "get_menu");
            using var menuResponse = await worker.SendAsync(menu, cancellation.Token);
            Assert.Equal(HttpStatusCode.OK, menuResponse.StatusCode);
            using var complete = CreateCompletionRequest(runId, lease, 1, capability, version);
            using var completeResponse = await worker.SendAsync(complete, cancellation.Token);
            Assert.Equal(HttpStatusCode.OK, completeResponse.StatusCode);

            using var created = await createTask;
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            Assert.Equal($"/agent/runs/{runId:D}", created.Headers.Location?.OriginalString);
            using var createdBody = JsonDocument.Parse(await created.Content.ReadAsStringAsync(cancellation.Token));
            Assert.Equal(8, createdBody.RootElement.GetProperty("candidates").GetArrayLength());
            using var first = CreateConfirmationRequest(runId, csrfToken, cookies);
            using var second = CreateConfirmationRequest(runId, csrfToken, cookies);
            var confirmations = await Task.WhenAll(
                client.SendAsync(first, cancellation.Token), client.SendAsync(second, cancellation.Token));
            try
            {
                Assert.Single(confirmations, response => response.StatusCode == HttpStatusCode.OK);
                Assert.Single(confirmations, response => response.StatusCode == HttpStatusCode.Conflict);
            }
            finally
            {
                foreach (var response in confirmations)
                    response.Dispose();
            }
        }
        finally
        {
            await cancellation.CancelAsync();
            if (!createTask.IsCompleted)
            {
                try { await createTask; }
                catch (OperationCanceledException) { }
            }
        }
    }

    [Fact]
    public async Task Public_read_hides_other_owners_and_rejects_changed_membership()
    {
        await using var db = fixture.CreateDbContext();
        await using var host = new ContextTestHost(db.Database.GetConnectionString()!);
        await using var scope = host.Services.CreateAsyncScope();
        var creator = scope.ServiceProvider.GetRequiredService<IGraph1RunCreator>();
        var input = new Graph1CreateRequest(Guid.NewGuid(), [new DateOnly(2026, 12, 20)],
            new TimeOnly(9, 0), new TimeOnly(21, 0), "p001");
        var created = await creator.CreateAsync(fixture.AccountId, fixture.SessionId, input, CancellationToken.None);
        Assert.True(created.IsSuccess);
        var userId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var username = $"graph1-reader-{userId:N}";
        db.Users.Add(new User
        {
            Id = userId,
            UserName = username,
            NormalizedUserName = username.ToUpperInvariant(),
            Email = $"{username}@example.test",
            NormalizedEmail = $"{username}@example.test".ToUpperInvariant(),
            PasswordHash = "synthetic-fixture-not-a-login",
            DisplayName = "Other synthetic user",
            Interests = JsonSerializer.SerializeToElement(Array.Empty<string>()),
            Status = "active"
        });
        db.Sessions.Add(new Session
        {
            Id = sessionId,
            AccountId = userId,
            TokenHash = SHA256.HashData(Encoding.UTF8.GetBytes(sessionId.ToString("N"))),
            ExpiresAt = DateTimeOffset.UtcNow.AddHours(1)
        });
        await db.SaveChangesAsync();
        try
        {
            using var client = fixture.CreateClient();
            using (var read = new HttpRequestMessage(HttpMethod.Get, $"/agent/runs/{created.Value.RunId:D}"))
            {
                read.Headers.Add("Cookie", $"session_id={sessionId:N}");
                using var response = await client.SendAsync(read);
                Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            }

            db.GroupMemberships.Add(new GroupMembership
            {
                GroupId = fixture.GroupId,
                AccountId = userId,
                CapVnd = 1
            });
            await db.SaveChangesAsync();
            using var ownerRead = new HttpRequestMessage(HttpMethod.Get, $"/agent/runs/{created.Value.RunId:D}");
            ownerRead.Headers.Add("Cookie", fixture.SessionCookie);
            using var changed = await client.SendAsync(ownerRead);
            Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode);
            using var body = JsonDocument.Parse(await changed.Content.ReadAsStringAsync());
            Assert.Equal("planning-context-changed", body.RootElement.GetProperty("code").GetString());
        }
        finally
        {
            await db.GroupMemberships.Where(item => item.GroupId == fixture.GroupId && item.AccountId == userId)
                .ExecuteDeleteAsync();
            await db.Sessions.Where(item => item.Id == sessionId).ExecuteDeleteAsync();
            await db.Users.Where(item => item.Id == userId).ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task Completion_fails_closed_when_staged_catalog_changes()
    {
        await using var db = fixture.CreateDbContext();
        await using var host = new ContextTestHost(db.Database.GetConnectionString()!);
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        await using var scope = host.Services.CreateAsyncScope();
        var creator = scope.ServiceProvider.GetRequiredService<IGraph1RunCreator>();
        var input = new Graph1CreateRequest(Guid.NewGuid(), [new DateOnly(2026, 12, 20)],
            new TimeOnly(9, 0), new TimeOnly(21, 0), "p001");
        var created = await creator.CreateAsync(fixture.AccountId, fixture.SessionId, input, CancellationToken.None);
        Assert.True(created.IsSuccess);
        var runId = created.Value.RunId;
        var intent = await db.Graph1DispatchIntents.AsNoTracking().SingleAsync(item => item.RunId == runId);
        using var claimRequest = CreateClaimRequest(runId, intent.CommandId);
        using var claimResponse = await client.SendAsync(claimRequest);
        Assert.Equal(HttpStatusCode.OK, claimResponse.StatusCode);
        using var claim = JsonDocument.Parse(await claimResponse.Content.ReadAsStringAsync());
        var lease = claim.RootElement.GetProperty("leaseId").GetGuid();
        var capability = claim.RootElement.GetProperty("capability").GetString()!;
        using (var search = CreateToolRequest(runId, lease, 1, capability, new { }, "search_places"))
        using (var response = await client.SendAsync(search))
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var proposal = new
        {
            candidates = Enumerable.Range(1, 8).Select(i => new
            {
                placeId = $"p{i:000}",
                scores = new[] { new { travelerAlias = "traveler-1", score = 8, reason = "Matches history." } }
            }).ToArray(),
            dayFramework = new[]
            {
                new { date = "2026-12-20", morning = new[] { "p001" }, afternoon = Array.Empty<string>(), evening = Array.Empty<string>() }
            }
        };
        using var proposalRequest = CreateProposalRequest(runId, lease, 1, capability, proposal);
        using var proposalResponse = await client.SendAsync(proposalRequest);
        Assert.Equal(HttpStatusCode.OK, proposalResponse.StatusCode);
        using var proposalBody = JsonDocument.Parse(await proposalResponse.Content.ReadAsStringAsync());
        var version = proposalBody.RootElement.GetProperty("proposalVersion").GetGuid();
        using (var menu = CreateToolRequest(runId, lease, 1, capability,
                   new { place = "candidate-shortlist" }, "get_menu"))
        using (var response = await client.SendAsync(menu))
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var originalDescription = await db.Places.AsNoTracking().Where(place => place.SourcePlaceId == "p001")
            .Select(place => place.Description).SingleAsync();
        try
        {
            await db.Places.Where(place => place.SourcePlaceId == "p001")
                .ExecuteUpdateAsync(setters => setters.SetProperty(place => place.Description, "Changed synthetic description"));
            using var completion = CreateCompletionRequest(runId, lease, 1, capability, version);
            using var response = await client.SendAsync(completion);
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("candidate-catalog-changed", body.RootElement.GetProperty("code").GetString());
            var run = await db.AgentRuns.AsNoTracking().SingleAsync(item => item.RunId == runId);
            Assert.Equal("failed", run.Status);
            Assert.Equal("candidate-catalog-changed", run.FailureCode);
            Assert.Null(run.CandidateCatalogSnapshot);
        }
        finally
        {
            await db.Places.Where(place => place.SourcePlaceId == "p001")
                .ExecuteUpdateAsync(setters => setters.SetProperty(place => place.Description, originalDescription));
        }
    }

    [Fact]
    public async Task Renewal_cannot_extend_the_worker_beyond_its_active_deadline()
    {
        await using var db = fixture.CreateDbContext();
        await using var host = new ContextTestHost(db.Database.GetConnectionString()!);
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        await using var scope = host.Services.CreateAsyncScope();
        var creator = scope.ServiceProvider.GetRequiredService<IGraph1RunCreator>();
        var input = new Graph1CreateRequest(Guid.NewGuid(), [new DateOnly(2026, 12, 20)],
            new TimeOnly(9, 0), new TimeOnly(21, 0), "p001");
        var created = await creator.CreateAsync(fixture.AccountId, fixture.SessionId, input, CancellationToken.None);
        Assert.True(created.IsSuccess);
        var intent = await db.Graph1DispatchIntents.AsNoTracking().SingleAsync(item => item.RunId == created.Value.RunId);
        using var request = CreateClaimRequest(created.Value.RunId, intent.CommandId);
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var claim = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var lease = claim.RootElement.GetProperty("leaseId").GetGuid();
        var capability = claim.RootElement.GetProperty("capability").GetString()!;
        var start = DateTimeOffset.UtcNow.AddSeconds(-80);
        await db.AgentRuns.Where(item => item.RunId == created.Value.RunId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.WorkerStartedAt, start));

        using var renewal = CreateRenewalRequest(created.Value.RunId, lease, 1, capability);
        using var renewed = await client.SendAsync(renewal);
        Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
        using var body = JsonDocument.Parse(await renewed.Content.ReadAsStringAsync());
        Assert.Equal(start.AddSeconds(90).ToUnixTimeMilliseconds(),
            body.RootElement.GetProperty("expiresAt").GetDateTimeOffset().ToUnixTimeMilliseconds());
    }

    [Fact]
    public async Task Recovery_fails_expired_workers_without_touching_live_or_unclaimed_runs()
    {
        await using var initial = fixture.CreateDbContext();
        await using var host = new ContextTestHost(initial.Database.GetConnectionString()!);
        await using var scope = host.Services.CreateAsyncScope();
        var creator = scope.ServiceProvider.GetRequiredService<IGraph1RunCreator>();
        var runIds = new List<Guid>();
        for (var index = 0; index < 4; index++)
        {
            var input = new Graph1CreateRequest(Guid.NewGuid(), [new DateOnly(2026, 12, 20)],
                new TimeOnly(9, 0), new TimeOnly(21, 0), "p001");
            var result = await creator.CreateAsync(fixture.AccountId, fixture.SessionId, input, CancellationToken.None);
            Assert.True(result.IsSuccess);
            runIds.Add(result.Value.RunId);
        }

        var now = DateTimeOffset.UtcNow;
        var lease = Guid.NewGuid();
        await initial.AgentRuns.Where(item => item.RunId == runIds[0]).ExecuteUpdateAsync(setters => setters
            .SetProperty(item => item.WorkerLeaseId, lease)
            .SetProperty(item => item.WorkerStartedAt, now.AddSeconds(-91))
            .SetProperty(item => item.WorkerLeaseExpiresAt, now.AddSeconds(-1)));
        await initial.AgentRuns.Where(item => item.RunId == runIds[1]).ExecuteUpdateAsync(setters => setters
            .SetProperty(item => item.WorkerLeaseId, lease)
            .SetProperty(item => item.WorkerStartedAt, now.AddSeconds(-40))
            .SetProperty(item => item.WorkerLeaseExpiresAt, now.AddSeconds(-1)));
        await initial.AgentRuns.Where(item => item.RunId == runIds[2]).ExecuteUpdateAsync(setters => setters
            .SetProperty(item => item.WorkerLeaseId, lease)
            .SetProperty(item => item.WorkerStartedAt, now)
            .SetProperty(item => item.WorkerLeaseExpiresAt, now.AddSeconds(25)));

        var job = new Graph1RecoveryJob(initial, NullLogger<Graph1RecoveryJob>.Instance);
        await job.RecoverAsync(CancellationToken.None);
        var runs = await initial.AgentRuns.AsNoTracking().Where(item => runIds.Contains(item.RunId))
            .ToDictionaryAsync(item => item.RunId);
        Assert.Equal("candidate-time-limit", runs[runIds[0]].FailureCode);
        Assert.Equal("worker-interrupted", runs[runIds[1]].FailureCode);
        Assert.Equal("failed", runs[runIds[0]].Status);
        Assert.Equal("failed", runs[runIds[1]].Status);
        Assert.Equal("collecting_candidates", runs[runIds[2]].Status);
        Assert.Equal("collecting_candidates", runs[runIds[3]].Status);
    }

    private static HttpRequestMessage CreateRequest(Guid runId, string? secret, string? capability)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, $"/internal/agent/runs/{runId:D}/context");
        if (secret is not null)
            request.Headers.Add("X-MCP-Secret-Key", secret);
        if (capability is not null)
            request.Headers.Add("X-Run-Capability", capability);
        return request;
    }

    private static HttpRequestMessage CreateClaimRequest(Guid runId, Guid commandId)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/internal/agent/runs/{runId:D}/claims")
        {
            Content = JsonContent.Create(new { commandId })
        };
        request.Headers.Add("X-MCP-Secret-Key", WorkerSecret);
        return request;
    }

    private static HttpRequestMessage CreateToolRequest(
        Guid runId, Guid leaseId, long fence, string capability, object arguments, string toolName = "get_profile")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp/tools")
        {
            Content = JsonContent.Create(new { runId, toolName, arguments })
        };
        request.Headers.Add("X-MCP-Secret-Key", WorkerSecret);
        request.Headers.Add("X-Run-Capability", capability);
        request.Headers.Add("X-Lease-Id", leaseId.ToString("D"));
        request.Headers.Add("X-Fencing-Token", fence.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return request;
    }

    private static HttpRequestMessage CreateProposalRequest(
        Guid runId, Guid leaseId, long fence, string capability, object proposal)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/internal/agent/runs/{runId:D}/proposal")
        {
            Content = JsonContent.Create(proposal)
        };
        request.Headers.Add("X-MCP-Secret-Key", WorkerSecret);
        request.Headers.Add("X-Run-Capability", capability);
        request.Headers.Add("X-Lease-Id", leaseId.ToString("D"));
        request.Headers.Add("X-Fencing-Token", fence.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return request;
    }

    private static HttpRequestMessage CreateCompletionRequest(
        Guid runId, Guid leaseId, long fence, string capability, Guid proposalVersion)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/internal/agent/runs/{runId:D}/candidate-completions")
        {
            Content = JsonContent.Create(new { proposalVersion })
        };
        request.Headers.Add("X-MCP-Secret-Key", WorkerSecret);
        request.Headers.Add("X-Run-Capability", capability);
        request.Headers.Add("X-Lease-Id", leaseId.ToString("D"));
        request.Headers.Add("X-Fencing-Token", fence.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return request;
    }

    private static HttpRequestMessage CreateRenewalRequest(
        Guid runId, Guid leaseId, long fence, string capability)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/internal/agent/runs/{runId:D}/lease-renewals")
        {
            Content = JsonContent.Create(new { })
        };
        request.Headers.Add("X-MCP-Secret-Key", WorkerSecret);
        request.Headers.Add("X-Run-Capability", capability);
        request.Headers.Add("X-Lease-Id", leaseId.ToString("D"));
        request.Headers.Add("X-Fencing-Token", fence.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return request;
    }

    private static HttpRequestMessage CreateConfirmationRequest(Guid runId, string csrfToken, string cookies)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/agent/runs/{runId:D}/candidate-confirmations")
        {
            Content = JsonContent.Create(new { selectedPlaceIds = SelectedPlaces, pinnedPlaceIds = PinnedPlaces })
        };
        request.Headers.Add("Cookie", cookies);
        request.Headers.Add("X-CSRF-TOKEN", csrfToken);
        return request;
    }

    private static HttpRequestMessage CreateFailureRequest(Guid runId, Guid leaseId, string capability, string code)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/internal/agent/runs/{runId:D}/failures")
        {
            Content = JsonContent.Create(new { code })
        };
        request.Headers.Add("X-MCP-Secret-Key", WorkerSecret);
        request.Headers.Add("X-Run-Capability", capability);
        request.Headers.Add("X-Lease-Id", leaseId.ToString("D"));
        request.Headers.Add("X-Fencing-Token", "1");
        return request;
    }

    private static HttpRequestMessage CreateWarningRequest(Guid runId, Guid leaseId, string capability, string code)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/internal/agent/runs/{runId:D}/warnings")
        {
            Content = JsonContent.Create(new { code })
        };
        request.Headers.Add("X-MCP-Secret-Key", WorkerSecret);
        request.Headers.Add("X-Run-Capability", capability);
        request.Headers.Add("X-Lease-Id", leaseId.ToString("D"));
        request.Headers.Add("X-Fencing-Token", "1");
        return request;
    }

    private static HttpRequestMessage CreateRepairRequest(Guid runId, Guid leaseId, string capability, Guid attemptId)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/internal/agent/runs/{runId:D}/repair-reservations")
        {
            Content = JsonContent.Create(new { attemptId })
        };
        request.Headers.Add("X-MCP-Secret-Key", WorkerSecret);
        request.Headers.Add("X-Run-Capability", capability);
        request.Headers.Add("X-Lease-Id", leaseId.ToString("D"));
        request.Headers.Add("X-Fencing-Token", "1");
        return request;
    }

    private sealed class ContextTestHost(string connectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = connectionString,
                    ["Graph1:WorkerSecret"] = WorkerSecret,
                    ["MCP:SecretKey"] = "synthetic-distinct-mcp-secret"
                }));
            builder.ConfigureTestServices(services => services.RemoveAll<IHostedService>());
        }
    }
}
