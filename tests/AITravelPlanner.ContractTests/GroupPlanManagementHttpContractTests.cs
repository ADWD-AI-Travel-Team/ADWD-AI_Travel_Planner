using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AITravelPlanner.Application.Schedules;
using Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace AITravelPlanner.ContractTests;

/// <summary>
/// Contract tests for group-level saved plan listing/pinning and owner-only
/// soft archival of never-saved private drafts. Saved plans are never deleted.
/// </summary>
public sealed class GroupPlanManagementHttpContractTests(Graph1PostgresFixture fixture)
    : IClassFixture<Graph1PostgresFixture>
{
    private static readonly string[] Dates = ["2026-12-14"];

    [Fact]
    public async Task Saved_plans_require_a_session()
    {
        using var client = fixture.CreateClient();
        using var response = await client.GetAsync($"/groups/{fixture.GroupId:D}/saved-plans");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        await AssertProblemCodeAsync(response, "unauthenticated");
    }

    [Fact]
    public async Task Saved_plans_hide_private_drafts_and_deny_nonmembers()
    {
        var (groupId, secondAccountId, secondSessionId) = await SeedGroupWithSecondMemberAsync();
        var savedId = await SeedScheduleAsync(groupId, fixture.AccountId, 1);
        var privateId = await SeedScheduleAsync(groupId, fixture.AccountId, null);
        await RemoveMembershipAsync(groupId, secondAccountId);

        using var client = fixture.CreateClient();
        using var denied = await SendAsync(
            client, HttpMethod.Get, $"/groups/{groupId:D}/saved-plans", secondSessionId);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        await AssertProblemCodeAsync(denied, "not-a-group-member");
        Assert.DoesNotContain(savedId.ToString("D"), await denied.Content.ReadAsStringAsync());

        using var owner = await SendAsync(
            client, HttpMethod.Get, $"/groups/{groupId:D}/saved-plans", fixture.SessionId);
        Assert.Equal(HttpStatusCode.OK, owner.StatusCode);
        using var body = JsonDocument.Parse(await owner.Content.ReadAsStringAsync());
        var items = body.RootElement.GetProperty("items");
        Assert.Equal(1, items.GetArrayLength());
        Assert.Equal(savedId, items[0].GetProperty("scheduleId").GetGuid());
        Assert.False(items[0].GetProperty("isPinned").GetBoolean());
        Assert.DoesNotContain(privateId.ToString("D"), await owner.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Pin_requires_csrf_and_rejects_unknown_properties()
    {
        using var client = fixture.CreateClient();
        var body = PinBody(null, 1);

        using var noCsrf = new HttpRequestMessage(HttpMethod.Put, $"/groups/{fixture.GroupId:D}/pinned-plan")
        {
            Content = Json(body)
        };
        noCsrf.Headers.Add("Cookie", $"session_id={fixture.SessionId:N}");
        using var forbidden = await client.SendAsync(noCsrf);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        await AssertProblemCodeAsync(forbidden, "security-validation-failed");

        var (csrf, cookie) = await GetCsrfAsync(client);
        using var unknown = WriteRequest(
            HttpMethod.Put, $"/groups/{fixture.GroupId:D}/pinned-plan",
            """{"scheduleId":null,"expectedGroupRevision":1,"ownerOverride":true}""",
            fixture.SessionId, csrf, cookie);
        using var invalid = await client.SendAsync(unknown);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        await AssertProblemCodeAsync(invalid, "unknown-property");
    }

    [Fact]
    public async Task Pin_rejects_private_drafts_and_other_groups_plans()
    {
        var (groupId, secondAccountId, _) = await SeedGroupWithSecondMemberAsync();
        var privateId = await SeedScheduleAsync(groupId, fixture.AccountId, null);
        var otherSavedId = await SeedScheduleAsync(fixture.GroupId, fixture.AccountId, 1);
        await RemoveMembershipAsync(groupId, secondAccountId);

        using var client = fixture.CreateClient();
        var (csrf, cookie) = await GetCsrfAsync(client);
        foreach (var target in new[] { privateId, otherSavedId })
        {
            using var request = WriteRequest(
                HttpMethod.Put, $"/groups/{groupId:D}/pinned-plan",
                PinBody(target, 1), fixture.SessionId, csrf, cookie);
            using var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            await AssertProblemCodeAsync(response, "plan-not-found");
        }
    }

    [Fact]
    public async Task Pin_is_idempotent_and_supports_unpin_and_stale_revision()
    {
        var groupId = fixture.GroupId;
        var savedId = await SeedScheduleAsync(groupId, fixture.AccountId, 1);
        using var client = fixture.CreateClient();
        var (csrf, cookie) = await GetCsrfAsync(client);

        using var first = await client.SendAsync(WriteRequest(
            HttpMethod.Put, $"/groups/{groupId:D}/pinned-plan",
            PinBody(savedId, 1), fixture.SessionId, csrf, cookie));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        using var firstBody = JsonDocument.Parse(await first.Content.ReadAsStringAsync());
        Assert.Equal(savedId, firstBody.RootElement.GetProperty("pinnedScheduleId").GetGuid());
        Assert.Equal(2, firstBody.RootElement.GetProperty("groupRevision").GetInt64());
        Assert.False(firstBody.RootElement.GetProperty("alreadyPinned").GetBoolean());

        using var repeat = await client.SendAsync(WriteRequest(
            HttpMethod.Put, $"/groups/{groupId:D}/pinned-plan",
            PinBody(savedId, 1), fixture.SessionId, csrf, cookie));
        Assert.Equal(HttpStatusCode.OK, repeat.StatusCode);
        using var repeatBody = JsonDocument.Parse(await repeat.Content.ReadAsStringAsync());
        Assert.True(repeatBody.RootElement.GetProperty("alreadyPinned").GetBoolean());
        Assert.Equal(2, repeatBody.RootElement.GetProperty("groupRevision").GetInt64());

        using var stale = await client.SendAsync(WriteRequest(
            HttpMethod.Put, $"/groups/{groupId:D}/pinned-plan",
            PinBody(null, 1), fixture.SessionId, csrf, cookie));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        await AssertProblemCodeAsync(stale, "stale-revision");

        using var unpin = await client.SendAsync(WriteRequest(
            HttpMethod.Put, $"/groups/{groupId:D}/pinned-plan",
            PinBody(null, 2), fixture.SessionId, csrf, cookie));
        Assert.Equal(HttpStatusCode.OK, unpin.StatusCode);
        using var unpinBody = JsonDocument.Parse(await unpin.Content.ReadAsStringAsync());
        Assert.Equal(JsonValueKind.Null, unpinBody.RootElement.GetProperty("pinnedScheduleId").ValueKind);
        Assert.Equal(3, unpinBody.RootElement.GetProperty("groupRevision").GetInt64());
    }

    [Fact]
    public async Task Private_draft_archive_requires_owner_and_is_idempotent()
    {
        var (groupId, secondAccountId, secondSessionId) = await SeedGroupWithSecondMemberAsync();
        var privateId = await SeedScheduleAsync(groupId, fixture.AccountId, null);
        using var client = fixture.CreateClient();
        var (csrf, cookie) = await GetCsrfAsync(client);

        using var other = WriteRequest(
            HttpMethod.Delete, $"/schedules/{privateId:D}/draft",
            string.Empty, secondSessionId, csrf, cookie);
        using var denied = await client.SendAsync(other);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        await AssertProblemCodeAsync(denied, "not-draft-owner");

        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var request = WriteRequest(
                HttpMethod.Delete, $"/schedules/{privateId:D}/draft",
                string.Empty, fixture.SessionId, csrf, cookie);
            using var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        using var read = await SendAsync(
            client, HttpMethod.Get, $"/schedules/{privateId:D}/draft", fixture.SessionId);
        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);

        using var list = await SendAsync(
            client, HttpMethod.Get, "/planner", fixture.SessionId);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.DoesNotContain(privateId.ToString("D"), await list.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Archive_rejects_a_saved_group_plan()
    {
        var savedId = await SeedScheduleAsync(fixture.GroupId, fixture.AccountId, 1);
        using var client = fixture.CreateClient();
        var (csrf, cookie) = await GetCsrfAsync(client);

        using var request = WriteRequest(
            HttpMethod.Delete, $"/schedules/{savedId:D}/draft",
            string.Empty, fixture.SessionId, csrf, cookie);
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await AssertProblemCodeAsync(response, "schedule-already-saved");
    }

    private async Task<Guid> SeedScheduleAsync(Guid groupId, Guid ownerId, long? savedRevision)
    {
        await using var db = fixture.CreateDbContext();
        var members = await db.GroupMemberships.AsNoTracking()
            .Where(item => item.GroupId == groupId)
            .OrderBy(item => item.AccountId)
            .Select(item => item.AccountId)
            .ToArrayAsync();
        var plan = new PlanningSession
        {
            PlanningSessionId = Guid.NewGuid(),
            CreationMode = "manual",
            OwnerAccountId = ownerId,
            GroupId = groupId,
            ClientSubmissionId = Guid.NewGuid(),
            StartingPlaceId = "p001",
            DailyStart = new TimeOnly(8, 0),
            DailyEnd = new TimeOnly(20, 0),
            Dates = JsonSerializer.SerializeToElement(Dates),
            TotalBudgetVnd = 1_000_000,
            Members = members.Select((accountId, index) => new PlanningMember
            {
                AccountId = accountId,
                TravelerAlias = $"traveler-{index + 1}",
                CapVnd = 500_000
            }).ToArray()
        };
        var days = JsonSerializer.Serialize(
            new[]
            {
                new SaveDay("2026-12-14",
                [
                    new SaveStop("p001", "08:00", "09:00",
                    [new SaveItem("p001-m1", "traveler-1", 1)])
                ])
            }, JsonSerializerOptions.Web);
        var schedule = new Schedule
        {
            PlanningSessionId = plan.PlanningSessionId,
            CurrentRevision = 1,
            SavedRevision = savedRevision
        };
        db.PlanningSessions.Add(plan);
        db.Schedules.Add(schedule);
        db.ScheduleRevisions.Add(new ScheduleRevision
        {
            ScheduleId = schedule.ScheduleId,
            Revision = 1,
            Days = days,
            RemovedPinnedPlaceIds = "[]",
            ContentHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(days))),
            EditedByAccountId = ownerId,
            SavedAt = savedRevision is null ? null : DateTimeOffset.UtcNow,
            SavedEvidence = savedRevision is null ? null : "{}"
        });
        await db.SaveChangesAsync();
        return schedule.ScheduleId;
    }

    private async Task<(Guid GroupId, Guid SecondAccountId, Guid SecondSessionId)> SeedGroupWithSecondMemberAsync()
    {
        var groupId = Guid.NewGuid();
        var secondAccountId = Guid.NewGuid();
        var secondSessionId = Guid.NewGuid();
        await using var db = fixture.CreateDbContext();
        db.Groups.Add(new TravelGroup
        {
            GroupId = groupId,
            CreatorAccountId = fixture.AccountId,
            Name = $"Group plans {groupId:N}",
            TotalBudgetVnd = 1_000_000
        });
        db.GroupMemberships.AddRange(
            new GroupMembership { GroupId = groupId, AccountId = fixture.AccountId, CapVnd = 500_000 },
            new GroupMembership { GroupId = groupId, AccountId = secondAccountId, CapVnd = 500_000 });
        db.Users.Add(new User
        {
            Id = secondAccountId,
            UserName = $"gp-{secondAccountId:N}",
            NormalizedUserName = $"GP-{secondAccountId:N}".ToUpperInvariant(),
            Email = $"gp-{secondAccountId:N}@example.test",
            NormalizedEmail = $"GP-{secondAccountId:N}@EXAMPLE.TEST",
            PasswordHash = "synthetic-fixture-not-a-login",
            DisplayName = "Group plans member",
            Status = "active"
        });
        db.Sessions.Add(new Session
        {
            Id = secondSessionId,
            AccountId = secondAccountId,
            ActiveGroupId = groupId,
            TokenHash = SHA256.HashData(Encoding.UTF8.GetBytes(secondSessionId.ToString("N"))),
            ExpiresAt = DateTimeOffset.UtcNow.AddHours(1)
        });
        await db.SaveChangesAsync();
        return (groupId, secondAccountId, secondSessionId);
    }

    private async Task RemoveMembershipAsync(Guid groupId, Guid accountId)
    {
        await using var db = fixture.CreateDbContext();
        db.GroupMemberships.Remove(await db.GroupMemberships.SingleAsync(
            item => item.GroupId == groupId && item.AccountId == accountId));
        await db.SaveChangesAsync();
    }

    private static string PinBody(Guid? scheduleId, long revision)
        => $$"""{"scheduleId":{{(scheduleId is null ? "null" : $"\"{scheduleId:D}\"")}},"expectedGroupRevision":{{revision}}}""";

    private static Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpMethod method, string path, Guid sessionId)
        => client.SendAsync(WriteRequest(method, path, string.Empty, sessionId));

    private static HttpRequestMessage WriteRequest(
        HttpMethod method,
        string path,
        string body,
        Guid sessionId,
        string? csrf = null,
        string? csrfCookie = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (body.Length > 0)
            request.Content = Json(body);
        request.Headers.Add("Cookie", csrfCookie is null
            ? $"session_id={sessionId:N}"
            : $"session_id={sessionId:N}; {csrfCookie}");
        if (csrf is not null)
            request.Headers.Add("X-CSRF-TOKEN", csrf);
        return request;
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

    private static StringContent Json(string body)
        => new(body, Encoding.UTF8, "application/json");

    private static async Task AssertProblemCodeAsync(HttpResponseMessage response, string code)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(code, document.RootElement.GetProperty("code").GetString());
    }
}
