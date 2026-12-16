using System.Net;
using System.Text;
using System.Text.Json;
using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AITravelPlanner.ContractTests;

/// <summary>
/// F5 private draft contract: binding the run's first revision, updating it, and
/// the owner-only rules. Save itself is covered by ScheduleSaveHttpContractTests.
/// </summary>
public sealed class ScheduleDraftHttpContractTests(Graph1PostgresFixture fixture)
    : IClassFixture<Graph1PostgresFixture>
{
    private static readonly string[] PlanDates = ["2026-12-14"];

    [Fact]
    public async Task Bind_requires_a_session()
    {
        var runId = await SeedRunAsync("candidates_confirmed");
        using var client = fixture.CreateClient();
        using var response = await client.PostAsync($"/agent/runs/{runId:D}/draft", Json(DaysBody()));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Bind_rejects_an_unknown_run()
    {
        using var client = fixture.CreateClient();
        var (csrf, cookie) = await GetCsrfAsync(client);
        using var response = await client.SendAsync(
            DraftRequest(Guid.NewGuid(), DaysBody(), csrf, cookie));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("run-not-found", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Bind_rejects_a_run_that_is_not_confirmed()
    {
        var runId = await SeedRunAsync("awaiting_candidate_confirmation");
        using var client = fixture.CreateClient();
        var (csrf, cookie) = await GetCsrfAsync(client);
        using var response = await client.SendAsync(DraftRequest(runId, DaysBody(), csrf, cookie));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("draft-not-ready", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Bind_rejects_another_members_run_without_content()
    {
        var otherOwner = Guid.NewGuid();
        await EnsureUserAsync(otherOwner);
        var runId = await SeedRunAsync("candidates_confirmed", otherOwner);
        using var client = fixture.CreateClient();
        var (csrf, cookie) = await GetCsrfAsync(client);
        using var response = await client.SendAsync(DraftRequest(runId, DaysBody(), csrf, cookie));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        Assert.Contains("not-schedule-owner", text);
        Assert.DoesNotContain("stops", text);
    }

    [Fact]
    public async Task Bind_rejects_an_invalid_body()
    {
        var runId = await SeedRunAsync("candidates_confirmed");
        using var client = fixture.CreateClient();
        var (csrf, cookie) = await GetCsrfAsync(client);
        var body = JsonSerializer.Serialize(new
        {
            days = new[]
            {
                new
                {
                    date = "2026-12-14",
                    stops = new[]
                    {
                        new
                        {
                            placeId = "p001",
                            startTime = "09:00",
                            endTime = "10:00",
                            items = new[] { new { itemId = "p001-m1", travelerAlias = "member-1", quantity = 1 } },
                            unexpected = true
                        }
                    }
                }
            }
        });
        using var response = await client.SendAsync(DraftRequest(runId, body, csrf, cookie));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("invalid-draft-request", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Bind_creates_revision_1_and_is_idempotent_per_run()
    {
        var runId = await SeedRunAsync("candidates_confirmed");
        using var client = fixture.CreateClient();
        var (csrf, cookie) = await GetCsrfAsync(client);

        using var first = await client.SendAsync(DraftRequest(runId, DaysBody(), csrf, cookie));
        var firstText = await first.Content.ReadAsStringAsync();
        Assert.True(first.StatusCode == HttpStatusCode.Created, firstText);
        using var firstBody = JsonDocument.Parse(firstText);
        var scheduleId = firstBody.RootElement.GetProperty("scheduleId").GetGuid();
        Assert.Equal(1, firstBody.RootElement.GetProperty("revision").GetInt64());
        Assert.Equal(JsonValueKind.Null, firstBody.RootElement.GetProperty("savedRevision").ValueKind);

        using var second = await client.SendAsync(DraftRequest(runId, DaysBody(), csrf, cookie));
        var secondText = await second.Content.ReadAsStringAsync();
        Assert.True(second.StatusCode == HttpStatusCode.OK, secondText);
        using var secondBody = JsonDocument.Parse(secondText);
        Assert.Equal(scheduleId, secondBody.RootElement.GetProperty("scheduleId").GetGuid());
        Assert.Equal(1, secondBody.RootElement.GetProperty("revision").GetInt64());

        await using var db = fixture.CreateDbContext();
        var schedule = await db.Schedules.SingleAsync(item => item.ScheduleId == scheduleId);
        Assert.Null(schedule.SavedRevision);
        Assert.Equal(1, schedule.CurrentRevision);
        Assert.Equal(1, await db.ScheduleRevisions.CountAsync(item => item.ScheduleId == scheduleId));
    }

    [Fact]
    public async Task Update_creates_a_new_revision_and_rejects_a_stale_one()
    {
        var runId = await SeedRunAsync("candidates_confirmed");
        using var client = fixture.CreateClient();
        var (csrf, cookie) = await GetCsrfAsync(client);
        Guid scheduleId;
        using (var bound = await client.SendAsync(DraftRequest(runId, DaysBody(), csrf, cookie)))
        {
            Assert.Equal(HttpStatusCode.Created, bound.StatusCode);
            using var body = JsonDocument.Parse(await bound.Content.ReadAsStringAsync());
            scheduleId = body.RootElement.GetProperty("scheduleId").GetGuid();
        }

        var edited = DaysBody(endTime: "10:15");
        using var update = await client.SendAsync(
            UpdateRequest(scheduleId, 1, edited, csrf, cookie));
        var updateText = await update.Content.ReadAsStringAsync();
        Assert.True(update.StatusCode == HttpStatusCode.OK, updateText);
        using var updateBody = JsonDocument.Parse(updateText);
        Assert.Equal(2, updateBody.RootElement.GetProperty("revision").GetInt64());

        await using (var db = fixture.CreateDbContext())
        {
            var schedule = await db.Schedules.SingleAsync(item => item.ScheduleId == scheduleId);
            Assert.Null(schedule.SavedRevision);
            Assert.Equal(2, schedule.CurrentRevision);
        }

        using var stale = await client.SendAsync(UpdateRequest(scheduleId, 1, edited, csrf, cookie));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Contains("revision-conflict", await stale.Content.ReadAsStringAsync());
    }

    // -- helpers ---------------------------------------------------------
    private static string DaysBody(string endTime = "10:00")
        => JsonSerializer.Serialize(new
        {
            days = new[]
            {
                new
                {
                    date = "2026-12-14",
                    stops = new[]
                    {
                        new
                        {
                            placeId = "p001",
                            startTime = "09:00",
                            endTime,
                            items = new[] { new { itemId = "p001-m1", travelerAlias = "member-1", quantity = 1 } }
                        }
                    }
                }
            }
        });

    private async Task<Guid> SeedRunAsync(string status, Guid? ownerId = null)
    {
        await using var db = fixture.CreateDbContext();
        var plan = new PlanningSession
        {
            PlanningSessionId = Guid.NewGuid(),
            OwnerAccountId = ownerId ?? fixture.AccountId,
            GroupId = fixture.GroupId,
            ClientSubmissionId = Guid.NewGuid(),
            StartingPlaceId = "p001",
            DailyStart = new TimeOnly(8, 0),
            DailyEnd = new TimeOnly(20, 0),
            Dates = JsonSerializer.SerializeToElement(PlanDates)
        };
        var run = new AgentRun { PlanningSessionId = plan.PlanningSessionId, Status = status };
        db.PlanningSessions.Add(plan);
        db.AgentRuns.Add(run);
        await db.SaveChangesAsync();
        return run.RunId;
    }

    private async Task EnsureUserAsync(Guid accountId)
    {
        await using var db = fixture.CreateDbContext();
        if (await db.Users.AnyAsync(item => item.Id == accountId))
            return;
        db.Users.Add(new User
        {
            Id = accountId,
            UserName = $"other-{accountId:N}",
            NormalizedUserName = $"OTHER-{accountId:N}".ToUpperInvariant(),
            Email = "other@example.test",
            NormalizedEmail = "OTHER@EXAMPLE.TEST",
            PasswordHash = "synthetic",
            DisplayName = "Other member",
            Status = "active"
        });
        await db.SaveChangesAsync();
    }

    private static async Task<(string Token, string Cookie)> GetCsrfAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/auth/csrf");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var token = document.RootElement.GetProperty("requestToken").GetString()
            ?? throw new InvalidOperationException("Missing CSRF token.");
        var cookie = string.Join(
            "; ",
            response.Headers.GetValues("Set-Cookie").Select(value => value.Split(';', 2)[0]));
        return (token, cookie);
    }

    private HttpRequestMessage DraftRequest(Guid runId, string body, string csrf, string cookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/agent/runs/{runId:D}/draft")
        {
            Content = Json(body)
        };
        request.Headers.Add("Cookie", $"session_id={fixture.SessionId:N}; {cookie}");
        request.Headers.Add("X-CSRF-TOKEN", csrf);
        return request;
    }

    private HttpRequestMessage UpdateRequest(
        Guid scheduleId, long revision, string days, string csrf, string cookie)
    {
        using var daysDocument = JsonDocument.Parse(days);
        var body = JsonSerializer.Serialize(new
        {
            revision,
            days = daysDocument.RootElement.GetProperty("days")
        });
        var request = new HttpRequestMessage(HttpMethod.Put, $"/schedules/{scheduleId:D}/draft")
        {
            Content = Json(body)
        };
        request.Headers.Add("Cookie", $"session_id={fixture.SessionId:N}; {cookie}");
        request.Headers.Add("X-CSRF-TOKEN", csrf);
        return request;
    }

    private static StringContent Json(string body)
        => new(body, Encoding.UTF8, "application/json");
}
