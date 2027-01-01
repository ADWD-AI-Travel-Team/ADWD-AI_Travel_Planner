using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AITravelPlanner.Application.Schedules;
using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AITravelPlanner.ContractTests;

/// <summary>
/// F7 contract: creating a private manual draft, reading it owner-only,
/// rejecting a stale private revision, and reusing F6 Save with idempotency
/// and validator failures. The manual-draft route is a proposal, so its tests
/// are expected to fail until the endpoint is implemented.
/// </summary>
public sealed class Feature7ManualPlanningHttpContractTests(Graph1PostgresFixture fixture)
    : IClassFixture<Graph1PostgresFixture>
{
    private static readonly string[] Dates = ["2026-12-14"];

    [Fact]
    public async Task Manual_drafts_require_a_session()
    {
        using var client = fixture.CreateClient();
        using var response = await client.PostAsync(
            "/schedules/manual-drafts", Json(ManualDraftBody(fixture.GroupId)));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Manual_drafts_reject_an_unconfigured_group_without_creating_a_session()
    {
        var groupId = await SeedUnconfiguredGroupAsync();
        await using var db = fixture.CreateDbContext();
        Assert.Equal(0, await db.PlanningSessions.CountAsync(item => item.GroupId == groupId));

        using var client = fixture.CreateClient();
        var (csrf, csrfCookie) = await GetCsrfAsync(client);
        using var request = WriteRequest(
            HttpMethod.Post,
            "/schedules/manual-drafts",
            ManualDraftBody(groupId),
            fixture.SessionId,
            csrf,
            csrfCookie);
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        await AssertProblemCodeAsync(response, "budget-not-configured");
        Assert.Equal(0, await db.PlanningSessions.CountAsync(item => item.GroupId == groupId));
    }

    [Fact]
    public async Task Manual_drafts_require_a_valid_csrf_token()
    {
        using var client = fixture.CreateClient();
        using var request = WriteRequest(
            HttpMethod.Post,
            "/schedules/manual-drafts",
            ManualDraftBody(fixture.GroupId),
            fixture.SessionId);
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await AssertProblemCodeAsync(response, "security-validation-failed");
    }

    [Fact]
    public async Task Manual_drafts_refuse_a_group_without_caller_membership()
    {
        var groupId = await SeedUnjoinedGroupAsync();
        using var client = fixture.CreateClient();
        var (csrf, csrfCookie) = await GetCsrfAsync(client);
        using var request = WriteRequest(
            HttpMethod.Post,
            "/schedules/manual-drafts",
            ManualDraftBody(groupId),
            fixture.SessionId,
            csrf,
            csrfCookie);
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        await AssertProblemCodeAsync(response, "group-not-found");
        await using var db = fixture.CreateDbContext();
        Assert.Equal(0, await db.PlanningSessions.CountAsync(item => item.GroupId == groupId));
    }

    [Fact]
    public async Task Manual_drafts_create_manual_context_and_empty_private_revision()
    {
        await using var db = fixture.CreateDbContext();
        var before = await db.PlanningSessions
            .Where(item => item.GroupId == fixture.GroupId)
            .Select(item => item.PlanningSessionId)
            .ToArrayAsync();

        using var client = fixture.CreateClient();
        var (csrf, csrfCookie) = await GetCsrfAsync(client);
        using var request = WriteRequest(
            HttpMethod.Post,
            "/schedules/manual-drafts",
            ManualDraftBody(fixture.GroupId),
            fixture.SessionId,
            csrf,
            csrfCookie);
        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Created, text);

        using var body = JsonDocument.Parse(text);
        var root = body.RootElement;
        Assert.NotEqual(Guid.Empty, root.GetProperty("scheduleId").GetGuid());
        Assert.Equal("manual", root.GetProperty("creationMode").GetString());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("runId").ValueKind);
        Assert.Equal(1, root.GetProperty("revision").GetInt64());
        Assert.Equal(0, root.GetProperty("days").GetArrayLength());

        var newPlans = await db.PlanningSessions
            .Where(item => item.GroupId == fixture.GroupId
                && !before.Contains(item.PlanningSessionId))
            .ToArrayAsync();
        var plan = Assert.Single(newPlans);
        Assert.Equal("manual", plan.CreationMode);
        Assert.Equal(fixture.AccountId, plan.OwnerAccountId);
        Assert.False(await db.AgentRuns.AnyAsync(item => item.PlanningSessionId == plan.PlanningSessionId));

        var schedule = await db.Schedules.SingleAsync(item => item.PlanningSessionId == plan.PlanningSessionId);
        Assert.Equal(1, schedule.CurrentRevision);
        Assert.Null(schedule.SavedRevision);
        var revision = await db.ScheduleRevisions.SingleAsync(item => item.ScheduleId == schedule.ScheduleId);
        Assert.Equal("[]", revision.Days);
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task Draft_read_is_private_to_its_owner()
    {
        var (groupId, secondSessionId) = await SeedGroupWithSecondMemberAsync();
        var (scheduleId, _) = await SeedManualScheduleAsync(groupId, fixture.AccountId, 1_000_000, 500_000);

        using var client = fixture.CreateClient();
        using var ownerRequest = ReadRequest($"/schedules/{scheduleId:D}/draft", fixture.SessionId);
        using var ownerResponse = await client.SendAsync(ownerRequest);
        Assert.Equal(HttpStatusCode.OK, ownerResponse.StatusCode);
        using var ownerBody = JsonDocument.Parse(await ownerResponse.Content.ReadAsStringAsync());
        Assert.Equal(scheduleId, ownerBody.RootElement.GetProperty("scheduleId").GetGuid());

        using var otherRequest = ReadRequest($"/schedules/{scheduleId:D}/draft", secondSessionId);
        using var otherResponse = await client.SendAsync(otherRequest);
        Assert.Equal(HttpStatusCode.NotFound, otherResponse.StatusCode);
        await AssertProblemCodeAsync(otherResponse, "draft-not-found");
        Assert.DoesNotContain("stops", await otherResponse.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Two_private_edits_from_one_revision_apply_once()
    {
        var (scheduleId, _) = await SeedManualScheduleAsync(fixture.GroupId, fixture.AccountId, 1_000_000, 500_000);
        var days = ValidDays(endTime: "10:15");
        using var client = fixture.CreateClient();
        var (csrf, csrfCookie) = await GetCsrfAsync(client);

        using var firstRequest = WriteRequest(
            HttpMethod.Put,
            $"/schedules/{scheduleId:D}/draft",
            UpdateBody(1, days),
            fixture.SessionId,
            csrf,
            csrfCookie);
        using var first = await client.SendAsync(firstRequest);
        var firstText = await first.Content.ReadAsStringAsync();
        Assert.True(first.StatusCode == HttpStatusCode.OK, firstText);
        using var firstBody = JsonDocument.Parse(firstText);
        Assert.Equal(2, firstBody.RootElement.GetProperty("revision").GetInt64());

        using var staleRequest = WriteRequest(
            HttpMethod.Put,
            $"/schedules/{scheduleId:D}/draft",
            UpdateBody(1, days),
            fixture.SessionId,
            csrf,
            csrfCookie);
        using var stale = await client.SendAsync(staleRequest);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        await AssertProblemCodeAsync(stale, "revision-conflict");

        await using var db = fixture.CreateDbContext();
        Assert.Equal(2, await db.ScheduleRevisions.CountAsync(item => item.ScheduleId == scheduleId));
        var schedule = await db.Schedules.SingleAsync(item => item.ScheduleId == scheduleId);
        Assert.Equal(2, schedule.CurrentRevision);
        Assert.Null(schedule.SavedRevision);
    }

    [Fact]
    public async Task Private_updates_reject_more_than_twelve_stops_in_a_day()
    {
        var (scheduleId, _) = await SeedManualScheduleAsync(fixture.GroupId, fixture.AccountId, 1_000_000, 500_000);
        var oversized = new[]
        {
            new SaveDay("2026-12-14", Enumerable.Range(1, 13)
                .Select(index => new SaveStop(
                    "p001", "09:00", "10:00", [new SaveItem("p001-m1", "member-1", 1)]))
                .ToArray())
        };
        using var client = fixture.CreateClient();
        var (csrf, csrfCookie) = await GetCsrfAsync(client);
        using var request = WriteRequest(
            HttpMethod.Put,
            $"/schedules/{scheduleId:D}/draft",
            UpdateBody(1, oversized),
            fixture.SessionId,
            csrf,
            csrfCookie);
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertProblemCodeAsync(response, "invalid-draft-request");
        await using var db = fixture.CreateDbContext();
        Assert.Equal(1, await db.ScheduleRevisions.CountAsync(item => item.ScheduleId == scheduleId));
    }

    [Fact]
    public async Task Updated_private_revision_can_be_saved_without_serialization_failure()
    {
        var (scheduleId, _) = await SeedManualScheduleAsync(fixture.GroupId, fixture.AccountId, 1_000_000, 500_000);
        var days = ValidDays();
        using var client = fixture.CreateClient();
        var (csrf, csrfCookie) = await GetCsrfAsync(client);

        using var updateRequest = WriteRequest(
            HttpMethod.Put,
            $"/schedules/{scheduleId:D}/draft",
            UpdateBody(1, days),
            fixture.SessionId,
            csrf,
            csrfCookie);
        using var updateResponse = await client.SendAsync(updateRequest);
        var updateText = await updateResponse.Content.ReadAsStringAsync();
        Assert.True(updateResponse.StatusCode == HttpStatusCode.OK, updateText);
        using var updated = JsonDocument.Parse(updateText);
        Assert.Equal(2, updated.RootElement.GetProperty("revision").GetInt64());

        using var saveRequest = WriteRequest(
            HttpMethod.Post,
            $"/schedules/{scheduleId:D}/save",
            JsonSerializer.Serialize(new
            {
                revision = 2L,
                days,
                removedPinnedPlaceIds = Array.Empty<string>()
            }, JsonSerializerOptions.Web),
            fixture.SessionId,
            csrf,
            csrfCookie,
            Guid.NewGuid());
        using var saveResponse = await client.SendAsync(saveRequest);
        var saveText = await saveResponse.Content.ReadAsStringAsync();
        Assert.True(saveResponse.StatusCode == HttpStatusCode.Created, saveText);
    }

    [Fact]
    public async Task Archived_draft_cannot_be_published_by_a_stale_client()
    {
        var (scheduleId, _) = await SeedManualScheduleAsync(fixture.GroupId, fixture.AccountId, 1_000_000, 500_000);
        var body = await SaveBodyAsync(scheduleId);
        using var client = fixture.CreateClient();
        var (csrf, cookie) = await GetCsrfAsync(client);
        using var discard = WriteRequest(HttpMethod.Delete, $"/schedules/{scheduleId:D}/draft",
            string.Empty, fixture.SessionId, csrf, cookie);
        using var archived = await client.SendAsync(discard);
        Assert.Equal(HttpStatusCode.NoContent, archived.StatusCode);
        using var save = WriteRequest(HttpMethod.Post, $"/schedules/{scheduleId:D}/save",
            body, fixture.SessionId, csrf, cookie, Guid.NewGuid());
        using var result = await client.SendAsync(save);
        Assert.Equal(HttpStatusCode.NotFound, result.StatusCode);
        await using var db = fixture.CreateDbContext();
        var row = await db.Schedules.SingleAsync(item => item.ScheduleId == scheduleId);
        Assert.NotNull(row.ArchivedAt);
        Assert.Null(row.SavedRevision);
        Assert.False(await db.ScheduleMutations.AnyAsync(item => item.ScheduleId == scheduleId));
    }

    [Fact]
    public async Task Save_replays_an_identical_manual_request_without_a_second_schedule()
    {
        var (scheduleId, planningId) = await SeedManualScheduleAsync(fixture.GroupId, fixture.AccountId, 1_000_000, 500_000);
        var body = await SaveBodyAsync(scheduleId);
        var mutationId = Guid.NewGuid();
        using var client = fixture.CreateClient();
        var (csrf, csrfCookie) = await GetCsrfAsync(client);

        using var firstRequest = WriteRequest(
            HttpMethod.Post,
            $"/schedules/{scheduleId:D}/save",
            body,
            fixture.SessionId,
            csrf,
            csrfCookie,
            mutationId);
        using var first = await client.SendAsync(firstRequest);
        var firstText = await first.Content.ReadAsStringAsync();
        Assert.True(first.StatusCode == HttpStatusCode.Created, firstText);

        using var retryRequest = WriteRequest(
            HttpMethod.Post,
            $"/schedules/{scheduleId:D}/save",
            body,
            fixture.SessionId,
            csrf,
            csrfCookie,
            mutationId);
        using var retry = await client.SendAsync(retryRequest);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        using var firstBody = JsonDocument.Parse(firstText);
        using var retryBody = JsonDocument.Parse(await retry.Content.ReadAsStringAsync());
        Assert.Equal(
            firstBody.RootElement.GetProperty("scheduleId").GetGuid(),
            retryBody.RootElement.GetProperty("scheduleId").GetGuid());

        await using var db = fixture.CreateDbContext();
        Assert.Equal(1, await db.Schedules.CountAsync(item => item.ScheduleId == scheduleId));
        var plan = await db.PlanningSessions.SingleAsync(item => item.PlanningSessionId == planningId);
        var saved = await db.ScheduleRevisions.SingleAsync(item => item.ScheduleId == scheduleId && item.Revision == 1);
        Assert.NotNull(plan.FirstSavedAt);
        Assert.Equal(saved.SavedAt, plan.FirstSavedAt);
        Assert.Equal(1, await db.ScheduleMutations.CountAsync(item => item.ScheduleId == scheduleId));
        Assert.Equal(1, (await db.Schedules.SingleAsync(item => item.ScheduleId == scheduleId)).SavedRevision);
    }

    [Fact]
    public async Task Save_rejects_a_manual_violation_without_publishing()
    {
        var (scheduleId, _) = await SeedManualScheduleAsync(fixture.GroupId, fixture.AccountId, 1_000_000, 500_000);
        var invalid = ValidDays(placeId: "p999");
        await using (var seedDb = fixture.CreateDbContext())
        {
            var revision = await seedDb.ScheduleRevisions
                .SingleAsync(item => item.ScheduleId == scheduleId && item.Revision == 1);
            seedDb.Entry(revision).Property(item => item.Days).CurrentValue =
                JsonSerializer.Serialize(invalid, JsonSerializerOptions.Web);
            await seedDb.SaveChangesAsync();
        }

        using var client = fixture.CreateClient();
        var (csrf, csrfCookie) = await GetCsrfAsync(client);
        using var request = WriteRequest(
            HttpMethod.Post,
            $"/schedules/{scheduleId:D}/save",
            JsonSerializer.Serialize(new
            {
                revision = 1L,
                days = invalid,
                removedPinnedPlaceIds = Array.Empty<string>()
            }, JsonSerializerOptions.Web),
            fixture.SessionId,
            csrf,
            csrfCookie,
            Guid.NewGuid());
        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.UnprocessableEntity, text);
        await AssertProblemCodeAsync(response, "invalid-schedule");
        Assert.Contains("V1", text);

        await using var db = fixture.CreateDbContext();
        Assert.Null((await db.Schedules.SingleAsync(item => item.ScheduleId == scheduleId)).SavedRevision);
    }

    [Fact]
    public async Task Private_updates_are_refused_after_save()
    {
        var (scheduleId, _) = await SeedManualScheduleAsync(fixture.GroupId, fixture.AccountId, 1_000_000, 500_000);
        using var client = fixture.CreateClient();
        var (csrf, csrfCookie) = await GetCsrfAsync(client);
        using (var saveRequest = WriteRequest(
                   HttpMethod.Post,
                   $"/schedules/{scheduleId:D}/save",
                   await SaveBodyAsync(scheduleId),
                   fixture.SessionId,
                   csrf,
                   csrfCookie,
                   Guid.NewGuid()))
        {
            using var saved = await client.SendAsync(saveRequest);
            Assert.True(saved.StatusCode == HttpStatusCode.Created, await saved.Content.ReadAsStringAsync());
        }

        using var updateRequest = WriteRequest(
            HttpMethod.Put,
            $"/schedules/{scheduleId:D}/draft",
            UpdateBody(1, ValidDays()),
            fixture.SessionId,
            csrf,
            csrfCookie);
        using var response = await client.SendAsync(updateRequest);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await AssertProblemCodeAsync(response, "draft-already-saved");
    }

    [Fact]
    public async Task Planner_list_shows_saved_plans_to_members_and_drafts_only_to_owners()
    {
        var (groupId, secondSessionId) = await SeedGroupWithSecondMemberAsync();
        var (ownerScheduleId, _) = await SeedManualScheduleAsync(groupId, fixture.AccountId, 1_000_000, 500_000);

        using var client = fixture.CreateClient();
        using var ownerRequest = ReadRequest("/planner", fixture.SessionId);
        using var ownerResponse = await client.SendAsync(ownerRequest);
        Assert.Equal(HttpStatusCode.OK, ownerResponse.StatusCode);
        using var ownerBody = JsonDocument.Parse(await ownerResponse.Content.ReadAsStringAsync());
        var ownerItem = ownerBody.RootElement.GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("scheduleId").GetGuid() == ownerScheduleId);
        Assert.True(ownerItem.GetProperty("isOwner").GetBoolean());
        Assert.False(ownerItem.GetProperty("isSaved").GetBoolean());
        Assert.Equal("manual", ownerItem.GetProperty("creationMode").GetString());

        using var otherRequest = ReadRequest("/planner", secondSessionId);
        using var otherResponse = await client.SendAsync(otherRequest);
        Assert.Equal(HttpStatusCode.OK, otherResponse.StatusCode);
        using var otherBody = JsonDocument.Parse(await otherResponse.Content.ReadAsStringAsync());
        Assert.DoesNotContain(
            otherBody.RootElement.GetProperty("items").EnumerateArray(),
            item => item.GetProperty("scheduleId").GetGuid() == ownerScheduleId);
    }

    [Fact]
    public async Task Planner_list_publishes_a_saved_plan_to_the_group()
    {
        var (groupId, secondSessionId) = await SeedGroupWithSecondMemberAsync();
        var (scheduleId, _) = await SeedManualScheduleAsync(groupId, fixture.AccountId, 1_000_000, 500_000);
        await using (var db = fixture.CreateDbContext())
        {
            var schedule = await db.Schedules.SingleAsync(item => item.ScheduleId == scheduleId);
            schedule.SavedRevision = schedule.CurrentRevision;
            await db.SaveChangesAsync();
        }

        using var client = fixture.CreateClient();
        using var request = ReadRequest("/planner", secondSessionId);
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var item = body.RootElement.GetProperty("items").EnumerateArray()
            .Single(entry => entry.GetProperty("scheduleId").GetGuid() == scheduleId);
        Assert.True(item.GetProperty("isSaved").GetBoolean());
        Assert.False(item.GetProperty("isOwner").GetBoolean());
    }

    [Fact]
    public async Task Planner_list_requires_a_session()
    {
        using var client = fixture.CreateClient();
        using var response = await client.GetAsync("/planner");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Schedule_context_is_owner_only_and_lists_group_members()
    {
        var (groupId, secondSessionId) = await SeedGroupWithSecondMemberAsync();
        var (scheduleId, _) = await SeedManualScheduleAsync(groupId, fixture.AccountId, 1_000_000, 500_000);

        using var client = fixture.CreateClient();
        using var ownerRequest = ReadRequest($"/schedules/{scheduleId:D}/context", fixture.SessionId);
        using var ownerResponse = await client.SendAsync(ownerRequest);
        var ownerText = await ownerResponse.Content.ReadAsStringAsync();
        Assert.True(ownerResponse.StatusCode == HttpStatusCode.OK, ownerText);
        using var ownerBody = JsonDocument.Parse(ownerText);
        Assert.Equal("manual", ownerBody.RootElement.GetProperty("creationMode").GetString());
        Assert.Equal(groupId, ownerBody.RootElement.GetProperty("groupId").GetGuid());
        Assert.Equal("08:00", ownerBody.RootElement.GetProperty("hours").GetProperty("from").GetString());
        Assert.Equal("20:00", ownerBody.RootElement.GetProperty("hours").GetProperty("to").GetString());
        var members = ownerBody.RootElement.GetProperty("members").EnumerateArray().ToArray();
        Assert.Equal(2, members.Length);
        Assert.Contains(members, member => member.GetProperty("isCurrentMember").GetBoolean());
        Assert.All(members, member => Assert.NotEqual(JsonValueKind.Null, member.GetProperty("capVnd").ValueKind));

        using var otherRequest = ReadRequest($"/schedules/{scheduleId:D}/context", secondSessionId);
        using var otherResponse = await client.SendAsync(otherRequest);
        Assert.Equal(HttpStatusCode.NotFound, otherResponse.StatusCode);
        await AssertProblemCodeAsync(otherResponse, "draft-not-found");
    }

    // -- helpers ---------------------------------------------------------
    private static string ManualDraftBody(Guid groupId)
        => JsonSerializer.Serialize(new
        {
            groupId = groupId.ToString("D"),
            dates = Dates,
            hours = new { from = "08:00", to = "20:00" },
            startingPoint = "p001"
        });

    private static SaveDay[] ValidDays(string endTime = "10:00", string placeId = "p001")
        => [new SaveDay("2026-12-14", [new SaveStop(placeId, "09:00", endTime,
            [new SaveItem("p001-m1", "member-1", 1)])])];

    private static string UpdateBody(long revision, SaveDay[] days)
        => JsonSerializer.Serialize(new { revision, days }, JsonSerializerOptions.Web);

    private async Task<string> SaveBodyAsync(Guid scheduleId)
    {
        await using var db = fixture.CreateDbContext();
        var daysJson = await db.ScheduleRevisions
            .Where(item => item.ScheduleId == scheduleId && item.Revision == 1)
            .Select(item => item.Days)
            .SingleAsync();
        var days = JsonSerializer.Deserialize<SaveDay[]>(daysJson, JsonSerializerOptions.Web)!;
        return JsonSerializer.Serialize(new
        {
            revision = 1L,
            days,
            removedPinnedPlaceIds = Array.Empty<string>()
        }, JsonSerializerOptions.Web);
    }

    private async Task<(Guid ScheduleId, Guid PlanningSessionId)> SeedManualScheduleAsync(
        Guid groupId, Guid ownerId, long totalBudgetVnd, long capVnd)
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
            TotalBudgetVnd = totalBudgetVnd,
            Members = members.Select((accountId, index) => new PlanningMember
            {
                PlanningSessionId = Guid.Empty,
                AccountId = accountId,
                TravelerAlias = $"member-{index + 1}",
                CapVnd = capVnd
            }).ToArray()
        };
        var schedule = new Schedule { PlanningSessionId = plan.PlanningSessionId };
        db.PlanningSessions.Add(plan);
        db.Schedules.Add(schedule);
        db.ScheduleRevisions.Add(new ScheduleRevision
        {
            ScheduleId = schedule.ScheduleId,
            Revision = 1,
            Days = JsonSerializer.Serialize(ValidDays(), JsonSerializerOptions.Web),
            RemovedPinnedPlaceIds = "[]",
            ContentHash = "manual-fixture",
            EditedByAccountId = ownerId
        });
        await db.SaveChangesAsync();
        return (schedule.ScheduleId, plan.PlanningSessionId);
    }

    private async Task<Guid> SeedUnconfiguredGroupAsync()
    {
        var groupId = Guid.NewGuid();
        await using var db = fixture.CreateDbContext();
        db.Groups.Add(new TravelGroup
        {
            GroupId = groupId,
            CreatorAccountId = fixture.AccountId,
            Name = $"F7 unconfigured {groupId:N}",
            TotalBudgetVnd = null
        });
        db.GroupMemberships.Add(new GroupMembership
        {
            GroupId = groupId,
            AccountId = fixture.AccountId,
            CapVnd = null
        });
        await db.SaveChangesAsync();
        return groupId;
    }

    private async Task<Guid> SeedUnjoinedGroupAsync()
    {
        var groupId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        await using var db = fixture.CreateDbContext();
        db.Users.Add(new User
        {
            Id = ownerId,
            UserName = $"f7-owner-{ownerId:N}",
            NormalizedUserName = $"F7-OWNER-{ownerId:N}".ToUpperInvariant(),
            Email = $"f7-owner-{ownerId:N}@example.test",
            NormalizedEmail = $"F7-OWNER-{ownerId:N}@EXAMPLE.TEST",
            PasswordHash = "synthetic-fixture-not-a-login",
            DisplayName = "F7 group owner",
            Status = "active"
        });
        db.Groups.Add(new TravelGroup
        {
            GroupId = groupId,
            CreatorAccountId = ownerId,
            Name = $"F7 unjoined {groupId:N}",
            TotalBudgetVnd = 1_000_000
        });
        db.GroupMemberships.Add(new GroupMembership
        {
            GroupId = groupId,
            AccountId = ownerId,
            CapVnd = 500_000
        });
        await db.SaveChangesAsync();
        return groupId;
    }

    private async Task<(Guid GroupId, Guid SecondSessionId)> SeedGroupWithSecondMemberAsync()
    {
        var groupId = Guid.NewGuid();
        var secondAccountId = Guid.NewGuid();
        var secondSessionId = Guid.NewGuid();
        await using var db = fixture.CreateDbContext();
        db.Groups.Add(new TravelGroup
        {
            GroupId = groupId,
            CreatorAccountId = fixture.AccountId,
            Name = $"F7 private {groupId:N}",
            TotalBudgetVnd = 1_000_000
        });
        db.GroupMemberships.AddRange(
            new GroupMembership { GroupId = groupId, AccountId = fixture.AccountId, CapVnd = 500_000 },
            new GroupMembership { GroupId = groupId, AccountId = secondAccountId, CapVnd = 500_000 });
        db.Users.Add(new User
        {
            Id = secondAccountId,
            UserName = $"f7-{secondAccountId:N}",
            NormalizedUserName = $"F7-{secondAccountId:N}".ToUpperInvariant(),
            Email = $"f7-{secondAccountId:N}@example.test",
            NormalizedEmail = $"F7-{secondAccountId:N}@EXAMPLE.TEST",
            PasswordHash = "synthetic-fixture-not-a-login",
            DisplayName = "F7 other member",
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
        return (groupId, secondSessionId);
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

    private static HttpRequestMessage ReadRequest(string path, Guid sessionId)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Cookie", $"session_id={sessionId:N}");
        return request;
    }

    private static HttpRequestMessage WriteRequest(
        HttpMethod method,
        string path,
        string body,
        Guid sessionId,
        string? csrf = null,
        string? csrfCookie = null,
        Guid? mutationId = null)
    {
        var request = new HttpRequestMessage(method, path) { Content = Json(body) };
        request.Headers.Add("Cookie", csrfCookie is null
            ? $"session_id={sessionId:N}"
            : $"session_id={sessionId:N}; {csrfCookie}");
        if (csrf is not null)
            request.Headers.Add("X-CSRF-TOKEN", csrf);
        if (mutationId is not null)
            request.Headers.Add("Idempotency-Key", mutationId.Value.ToString("D"));
        return request;
    }

    private static async Task AssertProblemCodeAsync(HttpResponseMessage response, string code)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(code, document.RootElement.GetProperty("code").GetString());
    }

    private static StringContent Json(string body)
        => new(body, Encoding.UTF8, "application/json");
}
