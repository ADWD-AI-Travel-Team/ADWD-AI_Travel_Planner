using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AITravelPlanner.Application.Schedules;
using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AITravelPlanner.ContractTests;

public sealed class ScheduleSaveHttpContractTests(Graph1PostgresFixture fixture)
    : IClassFixture<Graph1PostgresFixture>
{
    private static readonly string[] DatesFixture = ["2026-12-14"];
    [Fact]
    public async Task Save_requires_a_session()
    {
        using var client = fixture.CreateClient();
        using var response = await client.PostAsync($"/schedules/{Guid.NewGuid():D}/save", Json("{}"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Save_rejects_a_changed_membership_snapshot_without_content()
    {
        var (scheduleId, _) = await SeedScheduleAsync();
        await AddMemberAsync(Guid.NewGuid());
        var body = await DraftBodyAsync(scheduleId);
        using var client = fixture.CreateClient();
        var (csrf, csrfCookie) = await GetCsrfAsync(client);
        using var request = SaveRequest(scheduleId, body, csrf, csrfCookie);
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("stops", text);
        Assert.Contains("planning-context-changed", text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Save_refuses_another_members_schedule_without_content(bool invalidSize)
    {
        var owner = Guid.NewGuid();
        await AddMemberAsync(owner);
        var (scheduleId, _) = await SeedScheduleAsync(owner);
        var body = invalidSize
            ? """{"revision":1,"days":[],"removedPinnedPlaceIds":[]}"""
            : await DraftBodyAsync(scheduleId);
        using var client = fixture.CreateClient();
        var (csrf, csrfCookie) = await GetCsrfAsync(client);
        using var request = SaveRequest(scheduleId, body, csrf, csrfCookie);
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        Assert.Contains("not-schedule-owner", text);
        Assert.DoesNotContain("stops", text);
        await using var db = fixture.CreateDbContext();
        Assert.Null((await db.Schedules.SingleAsync(item => item.ScheduleId == scheduleId)).SavedRevision);
    }

    [Fact]
    public async Task Save_validates_and_returns_201_then_200_for_the_same_revision()
    {
        var (scheduleId, _) = await SeedScheduleAsync();
        var body = await DraftBodyAsync(scheduleId);
        var mutationId = Guid.NewGuid();
        using var client = fixture.CreateClient();
        var (csrf, csrfCookie) = await GetCsrfAsync(client);

        using var first = await client.SendAsync(
            SaveRequest(scheduleId, body, csrf, csrfCookie, mutationId));
        var firstText = await first.Content.ReadAsStringAsync();
        Assert.True(first.StatusCode == HttpStatusCode.Created, firstText);
        using var firstBody = JsonDocument.Parse(firstText);
        Assert.Equal(1, firstBody.RootElement.GetProperty("savedRevision").GetInt64());
        Assert.True(firstBody.RootElement.GetProperty("groupTotalVnd").GetInt64() >= 0);

        using var retry = await client.SendAsync(
            SaveRequest(scheduleId, body, csrf, csrfCookie, mutationId));
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        using var retryBody = JsonDocument.Parse(await retry.Content.ReadAsStringAsync());
        Assert.Equal(
            firstBody.RootElement.GetProperty("scheduleId").GetGuid(),
            retryBody.RootElement.GetProperty("scheduleId").GetGuid());
    }

    [Fact]
    public async Task Save_rejects_a_stale_revision_with_409()
    {
        var (scheduleId, _) = await SeedScheduleAsync();
        var body = await DraftBodyAsync(scheduleId);
        using var client = fixture.CreateClient();
        var (csrf, csrfCookie) = await GetCsrfAsync(client);
        using (var first = await client.SendAsync(
                   SaveRequest(scheduleId, body, csrf, csrfCookie)))
        {
            Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        }

        await using var db = fixture.CreateDbContext();
        var schedule = await db.Schedules
            .Where(item => item.ScheduleId == scheduleId)
            .SingleAsync();
        var days = await db.ScheduleRevisions
            .Where(item => item.ScheduleId == scheduleId)
            .Select(item => item.Days)
            .SingleAsync();
        db.ScheduleRevisions.Add(new ScheduleRevision
        {
            ScheduleId = scheduleId,
            Revision = 2,
            Days = days,
            RemovedPinnedPlaceIds = "[]",
            ContentHash = "second",
            EditedByAccountId = fixture.AccountId
        });
        schedule.CurrentRevision = 2;
        await db.SaveChangesAsync();

        using var stale = await client.SendAsync(
            SaveRequest(scheduleId, body, csrf, csrfCookie));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
    }

    [Fact]
    public async Task Save_rejects_an_invalid_schedule_with_422_and_rule_names()
    {
        var (scheduleId, _) = await SeedScheduleAsync();
        var days = await PersistedDaysAsync(scheduleId);
        var edited = new[]
        {
            days[0] with { Stops = new[] { days[0].Stops[0] with { PlaceId = "p999" } } }
        };
        // The review page persists edits as a draft revision before Save, so do the
        // same here: Save refuses content that is not the persisted revision.
        await using (var seedDb = fixture.CreateDbContext())
        {
            var revision = await seedDb.ScheduleRevisions
                .SingleAsync(item => item.ScheduleId == scheduleId && item.Revision == 1);
            seedDb.Entry(revision).Property(item => item.Days).CurrentValue =
                JsonSerializer.Serialize(edited, JsonSerializerOptions.Web);
            await seedDb.SaveChangesAsync();
        }
        var invalid = JsonSerializer.Serialize(new
        {
            revision = 1,
            days = edited,
            removedPinnedPlaceIds = Array.Empty<string>()
        }, JsonSerializerOptions.Web);
        using var client = fixture.CreateClient();
        var (csrf, csrfCookie) = await GetCsrfAsync(client);
        using var response = await client.SendAsync(
            SaveRequest(scheduleId, invalid, csrf, csrfCookie));

        Assert.True(response.StatusCode == HttpStatusCode.UnprocessableEntity, await response.Content.ReadAsStringAsync());
        Assert.Contains("\"V1\"", await response.Content.ReadAsStringAsync());

        await using var db = fixture.CreateDbContext();
        Assert.Null((await db.Schedules
            .Where(item => item.ScheduleId == scheduleId)
            .SingleAsync()).SavedRevision);
    }

    [Theory]
    [InlineData(0, 1, 1, 422, "schedule-too-large")]
    [InlineData(8, 1, 1, 422, "schedule-too-large")]
    [InlineData(1, 0, 1, 422, "schedule-too-large")]
    [InlineData(1, 13, 1, 422, "schedule-too-large")]
    [InlineData(7, 1, 1, 409, "draft-changed")]
    [InlineData(1, 12, 1, 409, "draft-changed")]
    [InlineData(8, 1, 2, 409, "revision-conflict")]
    public async Task Save_checks_revision_then_size_then_draft_content(
        int dayCount, int stopCount, int revision, int status, string code)
    {
        var (scheduleId, _) = await SeedScheduleAsync();
        var day = (await PersistedDaysAsync(scheduleId))[0];
        var edited = day with { Stops = Enumerable.Repeat(day.Stops[0], stopCount).ToArray() };
        var body = JsonSerializer.Serialize(new
        {
            revision,
            days = Enumerable.Repeat(edited, dayCount).ToArray(),
            removedPinnedPlaceIds = Array.Empty<string>()
        }, JsonSerializerOptions.Web);
        using var client = fixture.CreateClient();
        var (csrf, csrfCookie) = await GetCsrfAsync(client);
        using var request = SaveRequest(scheduleId, body, csrf, csrfCookie);
        using var response = await client.SendAsync(request);

        Assert.Equal((HttpStatusCode)status, response.StatusCode);
        Assert.Contains(code, await response.Content.ReadAsStringAsync());
        await using var db = fixture.CreateDbContext();
        Assert.Null((await db.Schedules.SingleAsync(item => item.ScheduleId == scheduleId)).SavedRevision);
    }

    [Fact]
    public async Task Save_requires_an_idempotency_key()
    {
        var (scheduleId, _) = await SeedScheduleAsync();
        var body = await DraftBodyAsync(scheduleId);
        using var client = fixture.CreateClient();
        var (csrf, csrfCookie) = await GetCsrfAsync(client);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/schedules/{scheduleId:D}/save")
        {
            Content = Json(body)
        };
        request.Headers.Add("Cookie", $"session_id={fixture.SessionId:N}; {csrfCookie}");
        request.Headers.Add("X-CSRF-TOKEN", csrf);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("invalid-idempotency-key", await response.Content.ReadAsStringAsync());
    }

    // -- helpers ---------------------------------------------------------
    private static async Task<(string Token, string Cookie)> GetCsrfAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/auth/csrf");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var token = document.RootElement.GetProperty("requestToken").GetString()
            ?? throw new InvalidOperationException("Missing CSRF token.");
        var cookie = string.Join(
            "; ",
            response.Headers.GetValues("Set-Cookie")
                .Select(value => value.Split(';', 2)[0]));
        return (token, cookie);
    }

    private async Task<(Guid ScheduleId, Guid RunId)> SeedScheduleAsync(Guid? owner = null)
    {
        await using var db = fixture.CreateDbContext();
        var group = await db.Groups
            .Include(item => item.Memberships)
            .SingleAsync(item => item.GroupId == fixture.GroupId);
        var memberships = group.Memberships.OrderBy(item => item.AccountId).ToArray();
        var plan = new PlanningSession
        {
            PlanningSessionId = Guid.NewGuid(),
            OwnerAccountId = owner ?? fixture.AccountId,
            GroupId = fixture.GroupId,
            ClientSubmissionId = Guid.NewGuid(),
            StartingPlaceId = "p001",
            DailyStart = new TimeOnly(8, 0),
            DailyEnd = new TimeOnly(20, 0),
            Dates = JsonSerializer.SerializeToElement(DatesFixture),
            TotalBudgetVnd = group.TotalBudgetVnd,
            Members = memberships.Select((membership, index) => new PlanningMember
            {
                PlanningSessionId = Guid.Empty,
                AccountId = membership.AccountId,
                TravelerAlias = $"member-{index + 1}",
                CapVnd = membership.CapVnd
            }).ToArray()
        };
        var run = new AgentRun { PlanningSessionId = plan.PlanningSessionId, Status = "candidates_confirmed" };
        db.PlanningSessions.Add(plan);
        db.AgentRuns.Add(run);
        var days = JsonSerializer.Serialize(new[]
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
                        items = new[]
                        {
                            new { itemId = "p001-m1", travelerAlias = "member-1", quantity = 1 }
                        }
                    }
                }
            }
        });
        var schedule = new Schedule { PlanningSessionId = plan.PlanningSessionId };
        db.Schedules.Add(schedule);
        db.ScheduleRevisions.Add(new ScheduleRevision
        {
            ScheduleId = schedule.ScheduleId,
            Revision = 1,
            Days = days,
            RemovedPinnedPlaceIds = "[]",
            ContentHash = "first",
            EditedByAccountId = owner ?? fixture.AccountId
        });
        await db.SaveChangesAsync();
        return (schedule.ScheduleId, run.RunId);
    }

    private async Task AddMemberAsync(Guid accountId)
    {
        await using var db = fixture.CreateDbContext();
        var name = $"member-{accountId:N}";
        db.Users.Add(new User
        {
            Id = accountId,
            UserName = name,
            NormalizedUserName = name.ToUpperInvariant(),
            Email = $"{name}@example.test",
            NormalizedEmail = $"{name.ToUpperInvariant()}@EXAMPLE.TEST",
            PasswordHash = "synthetic",
            DisplayName = "Other member",
            Status = "active"
        });
        db.GroupMemberships.Add(new GroupMembership
        {
            GroupId = fixture.GroupId,
            AccountId = accountId,
            CapVnd = 500_000
        });
        await db.SaveChangesAsync();
    }

    private async Task<string> DraftBodyAsync(Guid scheduleId)
    {
        var days = await PersistedDaysAsync(scheduleId);
        return JsonSerializer.Serialize(new
        {
            revision = 1,
            days = JsonSerializer.SerializeToElement(days, JsonSerializerOptions.Web),
            removedPinnedPlaceIds = Array.Empty<string>()
        });
    }

    private async Task<SaveDay[]> PersistedDaysAsync(Guid scheduleId)
    {
        await using var db = fixture.CreateDbContext();
        var revision = await db.ScheduleRevisions.AsNoTracking()
            .SingleAsync(item => item.ScheduleId == scheduleId && item.Revision == 1);
        return JsonSerializer.Deserialize<SaveDay[]>(revision.Days, JsonSerializerOptions.Web)!;
    }

    private HttpRequestMessage SaveRequest(
        Guid scheduleId,
        string body,
        string csrf,
        string csrfCookie,
        Guid? mutationId = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/schedules/{scheduleId:D}/save")
        {
            Content = Json(body)
        };
        request.Headers.Add("Cookie", $"session_id={fixture.SessionId:N}; {csrfCookie}");
        request.Headers.Add("X-CSRF-TOKEN", csrf);
        request.Headers.Add("Idempotency-Key", (mutationId ?? Guid.NewGuid()).ToString("D"));
        return request;
    }

    private static StringContent Json(string body)
        => new(body, Encoding.UTF8, "application/json");
}

