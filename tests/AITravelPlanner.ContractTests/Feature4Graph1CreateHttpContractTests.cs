using System.Data.Common;
using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using Domain.Entities;
using Infrastructure.Outbox;
using Infrastructure.Persistence.Contexts;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace AITravelPlanner.ContractTests;

public sealed class Feature4Graph1CreateHttpContractTests(Graph1PostgresFixture fixture)
    : IClassFixture<Graph1PostgresFixture>
{
    private const string CreatePath = "/agent/runs";
    private const string ValidBody =
        """{"dates":["2026-12-20"],"dailyWindow":{"startTime":"09:00","endTime":"21:00"},"startingPlaceId":"p001"}""";

    public static IEnumerable<object[]> InvalidBodies()
    {
        yield return ["malformed JSON", "{", "invalid-json"];
        yield return ["missing dates",
            """{"dailyWindow":{"startTime":"09:00","endTime":"21:00"},"startingPlaceId":"p001"}""",
            "invalid-agent-request"];
        yield return ["missing daily window",
            """{"dates":["2026-12-20"],"startingPlaceId":"p001"}""",
            "invalid-agent-request"];
        yield return ["missing starting place",
            """{"dates":["2026-12-20"],"dailyWindow":{"startTime":"09:00","endTime":"21:00"}}""",
            "invalid-agent-request"];
        yield return ["unknown group property",
            """{"dates":["2026-12-20"],"dailyWindow":{"startTime":"09:00","endTime":"21:00"},"startingPlaceId":"p001","groupId":"forged"}""",
            "invalid-agent-request"];
        yield return ["unknown window property",
            """{"dates":["2026-12-20"],"dailyWindow":{"startTime":"09:00","endTime":"21:00","timezone":"UTC"},"startingPlaceId":"p001"}""",
            "invalid-agent-request"];
        yield return ["null dates", Body("null"), "invalid-agent-request"];
        yield return ["empty dates", Body("[]"), "invalid-agent-request"];
        yield return ["eight dates",
            Body("""["2026-12-20","2026-12-21","2026-12-22","2026-12-23","2026-12-24","2026-12-25","2026-12-26","2026-12-27"]"""),
            "invalid-agent-request"];
        yield return ["invalid date", Body("""["2026-02-30"]"""), "invalid-agent-request"];
        yield return ["date format", Body("""["2026-1-01"]"""), "invalid-agent-request"];
        yield return ["nonconsecutive dates", Body("""["2026-12-20","2026-12-22"]"""), "invalid-agent-request"];
        yield return ["descending dates", Body("""["2026-12-21","2026-12-20"]"""), "invalid-agent-request"];
        yield return ["duplicate dates", Body("""["2026-12-20","2026-12-20"]"""), "invalid-agent-request"];
        yield return ["invalid time format", Body(start: "9:00"), "invalid-agent-request"];
        yield return ["24:00 end", Body(end: "24:00"), "invalid-agent-request"];
        yield return ["equal window", Body(start: "09:00", end: "09:00"), "invalid-agent-request"];
        yield return ["overnight window", Body(start: "21:00", end: "09:00"), "invalid-agent-request"];
        yield return ["blank starting place", Body(startingPlaceJson: "\"  \""), "invalid-agent-request"];
        yield return ["null starting place", Body(startingPlaceJson: "null"), "invalid-agent-request"];
        yield return ["non-string starting place", Body(startingPlaceJson: "12"), "invalid-agent-request"];
    }

    [Theory]
    [MemberData(nameof(InvalidBodies))]
    public async Task Invalid_request_body_is_rejected_without_creating_a_run(
        string scenario,
        string body,
        string expectedCode)
    {
        _ = scenario;
        using var client = fixture.CreateClient();
        using var request = await CreateRequestAsync(client, body, Guid.NewGuid().ToString("D"));
        var before = await ReadStateCountsAsync();

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, expectedCode);
        Assert.Equal(before, await ReadStateCountsAsync());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-uuid")]
    [InlineData("33333333333343338333333333333333")]
    [InlineData("{33333333-3333-4333-8333-333333333333}")]
    public async Task Missing_or_noncanonical_idempotency_key_is_rejected(string? key)
    {
        using var client = fixture.CreateClient();
        using var request = await CreateRequestAsync(client, ValidBody, key);
        var before = await ReadStateCountsAsync();

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid-agent-request");
        Assert.Equal(before, await ReadStateCountsAsync());
    }

    [Theory]
    [InlineData("p999")]
    [InlineData(" p001 ")]
    public async Task Starting_place_lookup_is_exact_and_unknown_ids_do_not_create_a_run(string placeId)
    {
        using var client = fixture.CreateClient();
        var body = Body(startingPlaceJson: JsonSerializer.Serialize(placeId));
        using var request = await CreateRequestAsync(client, body, Guid.NewGuid().ToString("D"));
        var before = await ReadStateCountsAsync();

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "starting-place-not-found");
        Assert.Equal(before, await ReadStateCountsAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Missing_group_total_or_member_cap_is_rejected_without_creating_a_run(bool missingTotal)
    {
        using var client = fixture.CreateClient();
        using var request = await CreateRequestAsync(client, ValidBody, Guid.NewGuid().ToString("D"));
        await using var dbContext = fixture.CreateDbContext();
        var group = await dbContext.Groups.SingleAsync(item => item.GroupId == fixture.GroupId);
        var membership = await dbContext.GroupMemberships.SingleAsync(item =>
            item.GroupId == fixture.GroupId && item.AccountId == fixture.AccountId);
        var originalTotal = group.TotalBudgetVnd;
        var originalCap = membership.CapVnd;
        Assert.NotNull(originalTotal);
        Assert.NotNull(originalCap);

        try
        {
            if (missingTotal)
            {
                group.TotalBudgetVnd = null;
            }
            else
            {
                membership.CapVnd = null;
            }

            await dbContext.SaveChangesAsync();
            var before = await ReadStateCountsAsync();
            using var response = await client.SendAsync(request);

            await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "budget-not-configured");
            Assert.Equal(before, await ReadStateCountsAsync());
        }
        finally
        {
            group.TotalBudgetVnd = originalTotal;
            membership.CapVnd = originalCap;
            await dbContext.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task Missing_cap_for_another_member_is_rejected_without_creating_a_run()
    {
        using var client = fixture.CreateClient();
        using var request = await CreateRequestAsync(client, ValidBody, Guid.NewGuid().ToString("D"));
        await using var dbContext = fixture.CreateDbContext();
        var otherMember = await AddSyntheticMemberAsync(dbContext, null);

        try
        {
            var before = await ReadStateCountsAsync();
            using var response = await client.SendAsync(request);

            await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "budget-not-configured");
            Assert.Equal(before, await ReadStateCountsAsync());
        }
        finally
        {
            dbContext.GroupMemberships.Remove(otherMember);
            await dbContext.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task Owner_without_active_group_membership_cannot_create_a_run()
    {
        using var client = fixture.CreateClient();
        using var request = await CreateRequestAsync(client, ValidBody, Guid.NewGuid().ToString("D"));
        await using var dbContext = fixture.CreateDbContext();
        var membership = await dbContext.GroupMemberships.SingleAsync(item =>
            item.GroupId == fixture.GroupId && item.AccountId == fixture.AccountId);
        dbContext.GroupMemberships.Remove(membership);
        await dbContext.SaveChangesAsync();

        try
        {
            var before = await ReadStateCountsAsync();
            using var response = await client.SendAsync(request);

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            Assert.Equal(before, await ReadStateCountsAsync());
        }
        finally
        {
            dbContext.GroupMemberships.Add(membership);
            await dbContext.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task Owner_without_an_active_group_cannot_create_a_run()
    {
        using var client = fixture.CreateClient();
        using var request = await CreateRequestAsync(client, ValidBody, Guid.NewGuid().ToString("D"));
        await using var dbContext = fixture.CreateDbContext();
        var session = await dbContext.Sessions.SingleAsync(item => item.Id == fixture.SessionId);
        var originalGroupId = session.ActiveGroupId;
        Assert.Equal(fixture.GroupId, originalGroupId);
        session.ActiveGroupId = null;
        await dbContext.SaveChangesAsync();

        try
        {
            var before = await ReadStateCountsAsync();
            using var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            Assert.Equal(before, await ReadStateCountsAsync());
        }
        finally
        {
            session.ActiveGroupId = originalGroupId;
            await dbContext.SaveChangesAsync();
        }
    }

    [Theory]
    [InlineData(1, "09:00", "21:00")]
    [InlineData(7, "00:00", "23:59")]
    public async Task Valid_boundary_request_returns_a_persisted_pending_run_without_a_worker(
        int dayCount,
        string start,
        string end)
    {
        using var client = fixture.CreateClient();
        var key = Guid.NewGuid();
        var dates = Enumerable.Range(0, dayCount)
            .Select(day => new DateOnly(2026, 12, 20).AddDays(day).ToString("yyyy-MM-dd"))
            .ToArray();
        var body = JsonSerializer.Serialize(new
        {
            dates,
            dailyWindow = new { startTime = start, endTime = end },
            startingPlaceId = "p001"
        });
        using var request = await CreateRequestAsync(client, body, key.ToString("D"));

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;
        Assert.Equal(
            new[] { "runId", "status" },
            root.EnumerateObject().Select(property => property.Name).OrderBy(name => name));
        var runId = root.GetProperty("runId").GetGuid();
        Assert.Equal("collecting_candidates", root.GetProperty("status").GetString());
        Assert.Equal($"/agent/runs/{runId:D}", response.Headers.Location?.OriginalString);

        await using var dbContext = fixture.CreateDbContext();
        var session = await dbContext.PlanningSessions.AsNoTracking()
            .Include(item => item.AgentRun)
            .SingleAsync(item => item.OwnerAccountId == fixture.AccountId && item.ClientSubmissionId == key);
        Assert.Equal(fixture.GroupId, session.GroupId);
        Assert.Equal(runId, session.AgentRun?.RunId);
        Assert.Equal("collecting_candidates", session.AgentRun?.Status);

        using var readRequest = new HttpRequestMessage(HttpMethod.Get, $"/agent/runs/{runId:D}");
        readRequest.Headers.Add("Cookie", fixture.SessionCookie);
        using var readResponse = await client.SendAsync(readRequest);
        Assert.Equal(HttpStatusCode.OK, readResponse.StatusCode);
        using var readDocument = JsonDocument.Parse(await readResponse.Content.ReadAsStringAsync());
        Assert.Equal("collecting_candidates", readDocument.RootElement.GetProperty("status").GetString());
        Assert.False(readDocument.RootElement.TryGetProperty("candidates", out _));
    }

    [Fact]
    public async Task Processing_replay_with_equivalent_json_returns_existing_run_without_new_state()
    {
        using var client = fixture.CreateClient();
        using var cancellation = new CancellationTokenSource();
        var key = Guid.NewGuid();
        using var initialRequest = await CreateRequestAsync(client, ValidBody, key.ToString("D"));
        var initialResponse = client.SendAsync(initialRequest, cancellation.Token);

        try
        {
            var runId = await WaitForRunAsync(key, initialResponse, cancellation.Token);
            var before = await ReadStateCountsAsync();
            const string equivalentBody =
                """{ "startingPlaceId": "p001", "dailyWindow": { "endTime": "21:00", "startTime": "09:00" }, "dates": [ "2026-12-20" ] }""";
            using var replayRequest = await CreateRequestAsync(client, equivalentBody, key.ToString("D"));

            using var replayResponse = await client.SendAsync(replayRequest);

            await AssertProblemAsync(replayResponse, HttpStatusCode.Conflict, "run-in-progress");
            using var document = JsonDocument.Parse(await replayResponse.Content.ReadAsStringAsync());
            Assert.Equal(runId, document.RootElement.GetProperty("runId").GetGuid());
            Assert.Equal(before, await ReadStateCountsAsync());
        }
        finally
        {
            await CancelAndDisposeResponseAsync(cancellation, initialResponse);
        }
    }

    [Fact]
    public async Task Replay_requires_owner_to_remain_in_original_group()
    {
        using var client = fixture.CreateClient();
        using var cancellation = new CancellationTokenSource();
        var key = Guid.NewGuid();
        using var initialRequest = await CreateRequestAsync(client, ValidBody, key.ToString("D"));
        using var replayRequest = await CreateRequestAsync(client, ValidBody, key.ToString("D"));
        var initialResponse = client.SendAsync(initialRequest, cancellation.Token);

        try
        {
            await WaitForRunAsync(key, initialResponse, cancellation.Token);
            await using var dbContext = fixture.CreateDbContext();
            var membership = await dbContext.GroupMemberships.SingleAsync(item =>
                item.GroupId == fixture.GroupId && item.AccountId == fixture.AccountId);
            dbContext.GroupMemberships.Remove(membership);
            await dbContext.SaveChangesAsync();

            try
            {
                var before = await ReadStateCountsAsync();
                using var replayResponse = await client.SendAsync(replayRequest);
                await AssertProblemAsync(replayResponse, HttpStatusCode.Forbidden, "group-membership-required");
                using var document = JsonDocument.Parse(await replayResponse.Content.ReadAsStringAsync());
                Assert.False(document.RootElement.TryGetProperty("candidates", out _));
                Assert.False(document.RootElement.TryGetProperty("runId", out _));
                Assert.Equal(before, await ReadStateCountsAsync());
            }
            finally
            {
                dbContext.GroupMemberships.Add(membership);
                await dbContext.SaveChangesAsync();
            }
        }
        finally
        {
            await CancelAndDisposeResponseAsync(cancellation, initialResponse);
        }
    }

    [Fact]
    public async Task Replay_rejects_changed_original_group_membership()
    {
        using var client = fixture.CreateClient();
        using var cancellation = new CancellationTokenSource();
        var key = Guid.NewGuid();
        using var initialRequest = await CreateRequestAsync(client, ValidBody, key.ToString("D"));
        using var replayRequest = await CreateRequestAsync(client, ValidBody, key.ToString("D"));
        var initialResponse = client.SendAsync(initialRequest, cancellation.Token);

        try
        {
            await WaitForRunAsync(key, initialResponse, cancellation.Token);
            await using var dbContext = fixture.CreateDbContext();
            var otherMember = await AddSyntheticMemberAsync(dbContext, 100_000);
            try
            {
                var before = await ReadStateCountsAsync();
                using var replayResponse = await client.SendAsync(replayRequest);
                await AssertProblemAsync(replayResponse, HttpStatusCode.Conflict, "planning-context-changed");
                using var document = JsonDocument.Parse(await replayResponse.Content.ReadAsStringAsync());
                Assert.False(document.RootElement.TryGetProperty("candidates", out _));
                Assert.Equal(before, await ReadStateCountsAsync());
            }
            finally
            {
                dbContext.GroupMemberships.Remove(otherMember);
                await dbContext.SaveChangesAsync();
            }
        }
        finally
        {
            await CancelAndDisposeResponseAsync(cancellation, initialResponse);
        }
    }

    [Fact]
    public async Task Replay_uses_original_group_when_active_group_changes()
    {
        using var client = fixture.CreateClient();
        using var cancellation = new CancellationTokenSource();
        var key = Guid.NewGuid();
        using var initialRequest = await CreateRequestAsync(client, ValidBody, key.ToString("D"));
        using var replayRequest = await CreateRequestAsync(client, ValidBody, key.ToString("D"));
        var initialResponse = client.SendAsync(initialRequest, cancellation.Token);

        try
        {
            var runId = await WaitForRunAsync(key, initialResponse, cancellation.Token);
            await using var dbContext = fixture.CreateDbContext();
            var otherGroup = new TravelGroup
            {
                CreatorAccountId = fixture.AccountId,
                Name = "Synthetic alternate group",
                TotalBudgetVnd = 1_000_000,
                Memberships =
                [
                    new GroupMembership
                    {
                        AccountId = fixture.AccountId,
                        CapVnd = 500_000
                    }
                ]
            };
            dbContext.Groups.Add(otherGroup);
            var session = await dbContext.Sessions.SingleAsync(item => item.Id == fixture.SessionId);
            var originalGroupId = session.ActiveGroupId;
            Assert.Equal(fixture.GroupId, originalGroupId);
            session.ActiveGroupId = otherGroup.GroupId;
            await dbContext.SaveChangesAsync();

            try
            {
                var before = await ReadStateCountsAsync();
                using var replayResponse = await client.SendAsync(replayRequest);
                await AssertProblemAsync(replayResponse, HttpStatusCode.Conflict, "run-in-progress");
                using var document = JsonDocument.Parse(await replayResponse.Content.ReadAsStringAsync());
                Assert.Equal(runId, document.RootElement.GetProperty("runId").GetGuid());
                Assert.Equal(before, await ReadStateCountsAsync());
                await using var verificationContext = fixture.CreateDbContext();
                var runGroupId = await verificationContext.PlanningSessions.AsNoTracking()
                    .Where(item => item.OwnerAccountId == fixture.AccountId && item.ClientSubmissionId == key)
                    .Select(item => item.GroupId)
                    .SingleAsync();
                Assert.Equal(fixture.GroupId, runGroupId);
            }
            finally
            {
                session.ActiveGroupId = originalGroupId;
                await dbContext.SaveChangesAsync();
            }
        }
        finally
        {
            await CancelAndDisposeResponseAsync(cancellation, initialResponse);
        }
    }

    [Fact]
    public async Task Replay_of_failed_run_redirects_even_after_twenty_four_hours()
    {
        using var client = fixture.CreateClient();
        using var cancellation = new CancellationTokenSource();
        var key = Guid.NewGuid();
        using var initialRequest = await CreateRequestAsync(client, ValidBody, key.ToString("D"));
        using var replayRequest = await CreateRequestAsync(client, ValidBody, key.ToString("D"));
        var initialResponse = client.SendAsync(initialRequest, cancellation.Token);

        try
        {
            var runId = await WaitForRunAsync(key, initialResponse, cancellation.Token);
            await using var dbContext = fixture.CreateDbContext();
            var changed = await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE agent_runs SET status = {"failed"}, failure_code = {"candidate-dispatch-timeout"} WHERE run_id = {runId}");
            Assert.Equal(1, changed);
            var past = DateTimeOffset.UtcNow.AddHours(-25);
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE planning_sessions SET opened_at = {past} WHERE owner_account_id = {fixture.AccountId} AND client_submission_id = {key}");
            var before = await ReadStateCountsAsync();

            using var replayResponse = await client.SendAsync(replayRequest);

            Assert.Equal(HttpStatusCode.SeeOther, replayResponse.StatusCode);
            Assert.True(replayResponse.Headers.CacheControl?.NoStore);
            Assert.Equal($"/agent/runs/{runId:D}", replayResponse.Headers.Location?.OriginalString);
            Assert.Equal(before, await ReadStateCountsAsync());
            using var readRequest = new HttpRequestMessage(HttpMethod.Get, $"/agent/runs/{runId:D}");
            readRequest.Headers.Add("Cookie", fixture.SessionCookie);
            using var readResponse = await client.SendAsync(readRequest);
            Assert.Equal(HttpStatusCode.OK, readResponse.StatusCode);
            using var document = JsonDocument.Parse(await readResponse.Content.ReadAsStringAsync());
            Assert.Equal("failed", document.RootElement.GetProperty("status").GetString());
            Assert.Equal("candidate-dispatch-timeout",
                document.RootElement.GetProperty("error").GetProperty("code").GetString());
            Assert.False(document.RootElement.TryGetProperty("candidates", out _));
        }
        finally
        {
            await CancelAndDisposeResponseAsync(cancellation, initialResponse);
        }
    }

    [Theory]
    [InlineData("""["2026-12-21"]""", "09:00", "21:00", "p001")]
    [InlineData("""["2026-12-20"]""", "10:00", "21:00", "p001")]
    [InlineData("""["2026-12-20"]""", "09:00", "20:00", "p001")]
    [InlineData("""["2026-12-20"]""", "09:00", "21:00", "p002")]
    public async Task Reusing_key_with_different_valid_request_is_rejected_without_new_state(
        string datesJson,
        string start,
        string end,
        string startingPlaceId)
    {
        using var client = fixture.CreateClient();
        using var cancellation = new CancellationTokenSource();
        var key = Guid.NewGuid();
        using var initialRequest = await CreateRequestAsync(client, ValidBody, key.ToString("D"));
        var initialResponse = client.SendAsync(initialRequest, cancellation.Token);

        try
        {
            await WaitForRunAsync(key, initialResponse, cancellation.Token);
            var before = await ReadStateCountsAsync();
            var changedBody = Body(datesJson, start, end, JsonSerializer.Serialize(startingPlaceId));
            using var replayRequest = await CreateRequestAsync(client, changedBody, key.ToString("D"));

            using var replayResponse = await client.SendAsync(replayRequest);

            await AssertProblemAsync(replayResponse, HttpStatusCode.Conflict, "idempotency-key-reused");
            Assert.Equal(before, await ReadStateCountsAsync());
        }
        finally
        {
            await CancelAndDisposeResponseAsync(cancellation, initialResponse);
        }
    }

    [Fact]
    public async Task Concurrent_same_key_creations_produce_one_run_and_correlated_outbox_data()
    {
        using var client = fixture.CreateClient();
        using var cancellation = new CancellationTokenSource();
        var key = Guid.NewGuid();
        var before = await ReadStateCountsAsync();
        await using var beforeContext = fixture.CreateDbContext();
        var previousIds = await beforeContext.OutboxMessages.Select(message => message.Id).ToArrayAsync();
        using var firstRequest = await CreateRequestAsync(client, ValidBody, key.ToString("D"));
        using var secondRequest = await CreateRequestAsync(client, ValidBody, key.ToString("D"));
        var firstResponse = client.SendAsync(firstRequest, cancellation.Token);
        var secondResponse = client.SendAsync(secondRequest, cancellation.Token);

        try
        {
            var responses = await Task.WhenAll(firstResponse, secondResponse).WaitAsync(TimeSpan.FromSeconds(60));
            var accepted = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Accepted);
            var replay = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
            using var acceptedDocument = JsonDocument.Parse(await accepted.Content.ReadAsStringAsync());
            var runId = acceptedDocument.RootElement.GetProperty("runId").GetGuid();
            await AssertProblemAsync(replay, HttpStatusCode.Conflict, "run-in-progress");
            using var replayDocument = JsonDocument.Parse(await replay.Content.ReadAsStringAsync());
            Assert.Equal(runId, replayDocument.RootElement.GetProperty("runId").GetGuid());

            var after = await ReadStateCountsAsync();
            Assert.Equal(before.Sessions + 1, after.Sessions);
            Assert.Equal(before.Runs + 1, after.Runs);
            await using var dbContext = fixture.CreateDbContext();
            var newMessages = await dbContext.OutboxMessages.AsNoTracking()
                .Where(message => !previousIds.Contains(message.Id))
                .ToArrayAsync();
            Assert.Contains(newMessages, item => ContainsRunId(item, runId));
        }
        finally
        {
            try
            {
                await CancelAndDisposeResponseAsync(cancellation, firstResponse);
            }
            finally
            {
                await CancelAndDisposeResponseAsync(cancellation, secondResponse);
            }
        }
    }

    [Fact]
    public async Task Run_and_correlated_outbox_message_are_visible_before_accepted_response()
    {
        using var client = fixture.CreateClient();
        using var cancellation = new CancellationTokenSource();
        var key = Guid.NewGuid();
        await using var beforeContext = fixture.CreateDbContext();
        var previousIds = await beforeContext.OutboxMessages.Select(message => message.Id).ToArrayAsync();
        using var request = await CreateRequestAsync(client, ValidBody, key.ToString("D"));
        var responseTask = client.SendAsync(request, cancellation.Token);

        try
        {
            var runId = await WaitForRunAsync(key, responseTask, cancellation.Token);
            await using var dbContext = fixture.CreateDbContext();
            var session = await dbContext.PlanningSessions.AsNoTracking()
                .Include(item => item.Members)
                .SingleAsync(item => item.OwnerAccountId == fixture.AccountId && item.ClientSubmissionId == key);
            Assert.Contains(session.Members, member => member.AccountId == fixture.AccountId);
            var newMessages = await dbContext.OutboxMessages.AsNoTracking()
                .Where(message => !previousIds.Contains(message.Id))
                .ToArrayAsync();
            Assert.Contains(newMessages, item => item.ProcessedOnUtc is null && ContainsRunId(item, runId));
            var message = newMessages.First(item => item.ProcessedOnUtc is null && ContainsRunId(item, runId));
            Assert.False(responseTask.IsCompleted);
            var response = await responseTask.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal(runId, document.RootElement.GetProperty("runId").GetGuid());
            await using var verificationContext = fixture.CreateDbContext();
            Assert.True(await verificationContext.OutboxMessages.AsNoTracking()
                .AnyAsync(item => item.Id == message.Id && item.ProcessedOnUtc == null));
        }
        finally
        {
            await CancelAndDisposeResponseAsync(cancellation, responseTask);
        }
    }

    [Fact]
    public async Task Outbox_insert_failure_rolls_back_session_members_and_run()
    {
        using var client = fixture.CreateClient();
        using var request = await CreateRequestAsync(client, ValidBody, Guid.NewGuid().ToString("D"));
        await using var dbContext = fixture.CreateDbContext();
        var before = await ReadStateCountsAsync();
        var membersBefore = await dbContext.PlanningMembers.CountAsync();

        try
        {
            await dbContext.Database.ExecuteSqlRawAsync(
                """
                CREATE SEQUENCE graph1_outbox_failure_attempts;
                CREATE FUNCTION graph1_reject_outbox() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    PERFORM nextval('graph1_outbox_failure_attempts');
                    RAISE EXCEPTION 'synthetic outbox failure';
                END;
                $$;
                CREATE TRIGGER graph1_reject_outbox BEFORE INSERT ON "OutboxMessages"
                    FOR EACH ROW EXECUTE FUNCTION graph1_reject_outbox();
                """);
            var probeId = Guid.NewGuid();
            var probeTime = DateTime.UtcNow;
            var failure = await Assert.ThrowsAsync<PostgresException>(async () =>
                await dbContext.Database.ExecuteSqlInterpolatedAsync(
                    $"""INSERT INTO "OutboxMessages" ("Id", "Type", "PayLoad", "OccurredOnUtc") VALUES ({probeId}, {"probe"}, {"{}"}, {probeTime})"""));
            Assert.Equal(PostgresErrorCodes.RaiseException, failure.SqlState);
            await dbContext.Database.ExecuteSqlRawAsync("ALTER SEQUENCE graph1_outbox_failure_attempts RESTART");

            using var response = await client.SendAsync(request);
            await dbContext.Database.OpenConnectionAsync();
            await using var command = dbContext.Database.GetDbConnection().CreateCommand();
            command.CommandText = "SELECT is_called FROM graph1_outbox_failure_attempts";
            var failureWasInjected = await command.ExecuteScalarAsync();
            Assert.True(failureWasInjected is true, "The outbox insert failure was not reached.");
            await AssertProblemAsync(response, HttpStatusCode.InternalServerError, "internal-error");
            Assert.Equal(before, await ReadStateCountsAsync());
            Assert.Equal(membersBefore, await dbContext.PlanningMembers.CountAsync());
        }
        finally
        {
            await dbContext.Database.ExecuteSqlRawAsync(
                """
                DROP TRIGGER IF EXISTS graph1_reject_outbox ON "OutboxMessages";
                DROP FUNCTION IF EXISTS graph1_reject_outbox();
                DROP SEQUENCE IF EXISTS graph1_outbox_failure_attempts;
                """);
        }
    }

    [Fact]
    public async Task Same_key_replay_retains_one_valid_planning_command()
    {
        using var client = fixture.CreateClient();
        using var cancellation = new CancellationTokenSource();
        var key = Guid.NewGuid();
        using var initialRequest = await CreateRequestAsync(client, ValidBody, key.ToString("D"));
        using var replayRequest = await CreateRequestAsync(client, ValidBody, key.ToString("D"));
        var initialResponse = client.SendAsync(initialRequest, cancellation.Token);

        try
        {
            var runId = await WaitForRunAsync(key, initialResponse, cancellation.Token);
            using var replayResponse = await client.SendAsync(replayRequest);
            await AssertProblemAsync(replayResponse, HttpStatusCode.Conflict, "run-in-progress");

            await using var dbContext = fixture.CreateDbContext();
            var messages = await dbContext.OutboxMessages.AsNoTracking().ToArrayAsync();
            var planningCommand = Assert.Single(messages, message =>
                message.Type.Split(',')[0].EndsWith("PlanningRequestedIntegrationEvent", StringComparison.Ordinal)
                && ContainsRunId(message, runId));
            Assert.Null(planningCommand.ProcessedOnUtc);
            using var document = JsonDocument.Parse(planningCommand.PayLoad);
            var root = document.RootElement;
            Assert.NotEqual(Guid.Empty, RequiredProperty(root, "id").GetGuid());
            Assert.NotEqual(Guid.Empty, RequiredProperty(root, "correlationId").GetGuid());
            Assert.Equal(runId, RequiredProperty(root, "runId").GetGuid());
            Assert.Equal(1, RequiredProperty(root, "schemaVersion").GetInt32());
            var timestamp = RequiredProperty(root, "creationDate").GetString();
            Assert.NotNull(timestamp);
            Assert.True(timestamp.EndsWith("Z", StringComparison.OrdinalIgnoreCase)
                || timestamp.EndsWith("+00:00", StringComparison.Ordinal));
            Assert.True(DateTimeOffset.TryParse(timestamp, out var created) && created.Offset == TimeSpan.Zero);
        }
        finally
        {
            await CancelAndDisposeResponseAsync(cancellation, initialResponse);
        }
    }

    [Fact]
    public async Task Pending_creation_waits_for_the_initial_deadline_before_returning_accepted()
    {
        using var client = fixture.CreateClient();
        using var cancellation = new CancellationTokenSource();
        var key = Guid.NewGuid();
        using var request = await CreateRequestAsync(client, ValidBody, key.ToString("D"));
        var totalTime = Stopwatch.StartNew();
        var responseTask = client.SendAsync(request, cancellation.Token);

        try
        {
            await WaitForRunAsync(key, responseTask, cancellation.Token);
            var observedTime = Stopwatch.StartNew();
            var response = await responseTask.WaitAsync(TimeSpan.FromSeconds(25));
            observedTime.Stop();
            totalTime.Stop();

            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
            Assert.True(totalTime.Elapsed >= TimeSpan.FromSeconds(20));
            Assert.InRange(observedTime.Elapsed, TimeSpan.FromSeconds(19.5), TimeSpan.FromSeconds(25));
        }
        finally
        {
            await CancelAndDisposeResponseAsync(cancellation, responseTask);
        }
    }

    [Fact]
    public async Task Initial_deadline_uses_twenty_seconds_after_run_and_command_commit()
    {
        var key = Guid.NewGuid();
        bool IsCommitted()
        {
            using var dbContext = fixture.CreateDbContext();
            var session = dbContext.PlanningSessions.AsNoTracking()
                .Include(item => item.AgentRun)
                .SingleOrDefault(item => item.OwnerAccountId == fixture.AccountId && item.ClientSubmissionId == key);
            return session?.AgentRun is not null
                && dbContext.OutboxMessages.AsNoTracking().AsEnumerable()
                    .Any(message => ContainsRunId(message, session.AgentRun.RunId));
        }

        var clock = new ObservedTimeProvider(IsCommitted);
        var commitObserver = new CommitObserver(IsCommitted, () => clock.Advance(TimeSpan.FromSeconds(3)));
        await using var host = fixture.CreateHost(clock, commitObserver);
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = false
        });
        using var cancellation = new CancellationTokenSource();
        using var request = await CreateRequestAsync(client, ValidBody, key.ToString("D"));
        var responseTask = client.SendAsync(request, cancellation.Token);

        try
        {
            await WaitForRunAsync(key, responseTask, cancellation.Token);
            await commitObserver.Committed.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.True(await clock.DeadlineRegistered.WaitAsync(TimeSpan.FromSeconds(5)),
                "The 20-second timer must start after the run and its outbox command are committed.");
            clock.Advance(TimeSpan.FromMilliseconds(16_999));
            Assert.NotSame(responseTask, await Task.WhenAny(responseTask, Task.Delay(250)));

            clock.Advance(TimeSpan.FromMilliseconds(1));
            var response = await responseTask.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        }
        finally
        {
            await CancelAndDisposeResponseAsync(cancellation, responseTask);
        }
    }

    [Fact]
    public async Task Test_host_exposes_controlled_time_and_observes_committed_transactions()
    {
        var clock = new ObservedTimeProvider(() => true);
        var observer = new CommitObserver(() => true, () => clock.Advance(TimeSpan.FromSeconds(3)));
        await using var host = fixture.CreateHost(clock, observer);
        await using var scope = host.Services.CreateAsyncScope();
        Assert.Same(clock, scope.ServiceProvider.GetRequiredService<TimeProvider>());
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var before = clock.GetUtcNow();
        await using var transaction = await dbContext.Database.BeginTransactionAsync();

        await transaction.CommitAsync();

        await observer.Committed.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(before.AddSeconds(3), clock.GetUtcNow());
        var delay = Task.Delay(TimeSpan.FromSeconds(20), clock);
        clock.Advance(TimeSpan.FromMilliseconds(19_999));
        Assert.False(delay.IsCompleted);
        clock.Advance(TimeSpan.FromMilliseconds(1));
        await delay.WaitAsync(TimeSpan.FromSeconds(5));
    }

    private sealed class ObservedTimeProvider(Func<bool> isCommitted) : TimeProvider
    {
        private readonly FakeTimeProvider clock = new(DateTimeOffset.UtcNow);
        private readonly TaskCompletionSource<bool> deadlineRegistered =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<bool> DeadlineRegistered => deadlineRegistered.Task;

        public override DateTimeOffset GetUtcNow() => clock.GetUtcNow();
        public override long GetTimestamp() => clock.GetTimestamp();
        public override long TimestampFrequency => clock.TimestampFrequency;
        public override TimeZoneInfo LocalTimeZone => clock.LocalTimeZone;

        public void Advance(TimeSpan amount) => clock.Advance(amount);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            if (dueTime > TimeSpan.Zero && dueTime <= TimeSpan.FromSeconds(20)
                && period == Timeout.InfiniteTimeSpan && isCommitted())
            {
                var timer = clock.CreateTimer(callback, state, dueTime, period);
                deadlineRegistered.TrySetResult(true);
                return timer;
            }

            return clock.CreateTimer(callback, state, dueTime, period);
        }
    }

    private sealed class CommitObserver(Func<bool> isCommitted, Action afterCommit) : DbTransactionInterceptor
    {
        private int observed;
        private readonly TaskCompletionSource committed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task Committed => committed.Task;

        public override void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData)
            => Observe();

        public override Task TransactionCommittedAsync(
            DbTransaction transaction,
            TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            Observe();
            return Task.CompletedTask;
        }

        private void Observe()
        {
            if (Volatile.Read(ref observed) == 0 && isCommitted() && Interlocked.Exchange(ref observed, 1) == 0)
            {
                afterCommit();
                committed.TrySetResult();
            }
        }
    }

    private async Task<GroupMembership> AddSyntheticMemberAsync(
        AppDbContext dbContext,
        long? cap)
    {
        var accountId = Guid.NewGuid();
        var userName = $"graph1-{accountId:N}";
        dbContext.Users.Add(new User
        {
            Id = accountId,
            UserName = userName,
            NormalizedUserName = userName.ToUpperInvariant(),
            Email = $"{userName}@example.test",
            NormalizedEmail = $"{userName.ToUpperInvariant()}@EXAMPLE.TEST",
            PasswordHash = "synthetic-fixture-not-a-login",
            DisplayName = "Synthetic member",
            Status = "active"
        });
        var membership = new GroupMembership
        {
            GroupId = fixture.GroupId,
            AccountId = accountId,
            CapVnd = cap
        };
        dbContext.GroupMemberships.Add(membership);
        await dbContext.SaveChangesAsync();
        return membership;
    }

    private async Task<Guid> WaitForRunAsync(
        Guid key,
        Task<HttpResponseMessage> responseTask,
        CancellationToken cancellationToken)
    {
        var elapsed = Stopwatch.StartNew();
        while (elapsed.Elapsed < TimeSpan.FromSeconds(30))
        {
            if (responseTask.IsCompleted)
            {
                var response = await responseTask;
                Assert.Fail($"Creation returned {(int)response.StatusCode} before the run was observed.");
            }

            await using var dbContext = fixture.CreateDbContext();
            var session = await dbContext.PlanningSessions.AsNoTracking()
                .Include(item => item.AgentRun)
                .SingleOrDefaultAsync(
                    item => item.OwnerAccountId == fixture.AccountId && item.ClientSubmissionId == key,
                    cancellationToken);
            if (session is not null)
            {
                Assert.NotNull(session.AgentRun);
                return session.AgentRun.RunId;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken);
        }

        throw new TimeoutException("The run was not observed within the test's 30-second limit.");
    }

    private static async Task CancelAndDisposeResponseAsync(
        CancellationTokenSource cancellation,
        Task<HttpResponseMessage> responseTask)
    {
        cancellation.Cancel();
        try
        {
            using var response = await responseTask;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
    }

    private static bool ContainsRunId(OutboxMessage message, Guid runId)
    {
        using var document = JsonDocument.Parse(message.PayLoad);
        return ContainsRunId(document.RootElement, runId);
    }

    private static JsonElement RequiredProperty(JsonElement element, string name)
        => Assert.Single(element.EnumerateObject(),
            property => property.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;

    private static bool ContainsRunId(JsonElement element, Guid runId)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (property.Name.Equals("runId", StringComparison.OrdinalIgnoreCase)
                    && property.Value.ValueKind == JsonValueKind.String
                    && Guid.TryParse(property.Value.GetString(), out var value)
                    && value == runId)
                {
                    return true;
                }

                if (ContainsRunId(property.Value, runId))
                {
                    return true;
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            return element.EnumerateArray().Any(item => ContainsRunId(item, runId));
        }

        return false;
    }

    private async Task<HttpRequestMessage> CreateRequestAsync(HttpClient client, string body, string? key)
    {
        using var csrfRequest = new HttpRequestMessage(HttpMethod.Get, "/auth/csrf");
        csrfRequest.Headers.Add("Cookie", fixture.SessionCookie);
        using var csrfResponse = await client.SendAsync(csrfRequest);
        Assert.Equal(HttpStatusCode.OK, csrfResponse.StatusCode);
        using var document = JsonDocument.Parse(await csrfResponse.Content.ReadAsStringAsync());
        var token = document.RootElement.GetProperty("requestToken").GetString()
            ?? throw new InvalidOperationException("Missing CSRF token.");
        var cookies = csrfResponse.Headers.GetValues("Set-Cookie")
            .Select(value => value.Split(';', 2)[0])
            .Append(fixture.SessionCookie);

        var request = new HttpRequestMessage(HttpMethod.Post, CreatePath)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("Cookie", string.Join("; ", cookies));
        request.Headers.Add("X-CSRF-TOKEN", token);
        request.Headers.Add("Origin", "https://frontend.example");
        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        return request;
    }

    private async Task<(int Sessions, int Runs, int Outbox)> ReadStateCountsAsync()
    {
        await using var dbContext = fixture.CreateDbContext();
        return (
            await dbContext.PlanningSessions.CountAsync(),
            await dbContext.AgentRuns.CountAsync(),
            await dbContext.OutboxMessages.CountAsync());
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;
        Assert.Equal($"https://ai-travel.example/problems/{code}", root.GetProperty("type").GetString());
        Assert.Equal((int)status, root.GetProperty("status").GetInt32());
        Assert.Equal(code, root.GetProperty("code").GetString());
        Assert.Equal(JsonValueKind.String, root.GetProperty("title").ValueKind);
        Assert.Equal(JsonValueKind.String, root.GetProperty("detail").ValueKind);
        Assert.Equal(JsonValueKind.String, root.GetProperty("instance").ValueKind);
    }

    private static string Body(
        string datesJson = "[\"2026-12-20\"]",
        string start = "09:00",
        string end = "21:00",
        string startingPlaceJson = "\"p001\"")
        => "{\"dates\":" + datesJson
            + ",\"dailyWindow\":{\"startTime\":" + JsonSerializer.Serialize(start)
            + ",\"endTime\":" + JsonSerializer.Serialize(end)
            + "},\"startingPlaceId\":" + startingPlaceJson + "}";
}
