using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AITravelPlanner.Application.Schedules;
using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace AITravelPlanner.ContractTests;

/// <summary>
/// F8 contract: shared working-copy reads and updates on saved group schedules,
/// optimistic concurrency with durable retry receipts, pin-removal
/// acknowledgment, bounded update attempts, and F6 owner-only publication.
/// The working-copy routes are proposals, so these tests are expected to fail
/// until the endpoints are implemented.
/// </summary>
public sealed class Feature8CollaborativeWorkingCopyHttpContractTests(Graph1PostgresFixture fixture)
    : IClassFixture<Graph1PostgresFixture>
{
    private static readonly string[] Dates = ["2026-12-14"];

    [Fact]
    public async Task Working_copy_reads_require_a_session()
    {
        var (scheduleId, _) = await SeedSavedScheduleAsync(fixture.GroupId, fixture.AccountId, 1, ValidDays());
        using var client = fixture.CreateClient();
        using var response = await client.GetAsync($"/schedules/{scheduleId:D}/working-copy");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        await AssertProblemCodeAsync(response, "unauthenticated");
        Assert.DoesNotContain("days", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Working_copy_reads_reject_a_nonmember_without_content()
    {
        var (groupId, secondAccountId, secondSessionId) = await SeedGroupWithSecondMemberAsync();
        var (scheduleId, _) = await SeedSavedScheduleAsync(groupId, fixture.AccountId, 1, ValidDays());
        await RemoveMembershipAsync(groupId, secondAccountId);

        using var client = fixture.CreateClient();
        using var response = await SendReadAsync(client, $"/schedules/{scheduleId:D}/working-copy", secondSessionId);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await AssertProblemCodeAsync(response, "group-membership-required");
        var text = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("\"days\"", text);
        Assert.DoesNotContain("p001", text);
    }

    [Fact]
    public async Task Working_copy_reads_hide_never_saved_private_drafts()
    {
        var (groupId, _, secondSessionId) = await SeedGroupWithSecondMemberAsync();
        var (scheduleId, _) = await SeedSavedScheduleAsync(groupId, fixture.AccountId, null, ValidDays());

        using var client = fixture.CreateClient();
        using var ownerResponse = await SendReadAsync(
            client, $"/schedules/{scheduleId:D}/working-copy", fixture.SessionId);
        using var otherResponse = await SendReadAsync(
            client, $"/schedules/{scheduleId:D}/working-copy", secondSessionId);

        Assert.Equal(HttpStatusCode.NotFound, ownerResponse.StatusCode);
        await AssertProblemCodeAsync(ownerResponse, "schedule-not-found");
        Assert.Equal(HttpStatusCode.NotFound, otherResponse.StatusCode);
        await AssertProblemCodeAsync(otherResponse, "schedule-not-found");
        Assert.DoesNotContain("p001", await ownerResponse.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Working_copy_read_starts_from_saved_content_without_creating_a_revision()
    {
        var (groupId, _, secondSessionId) = await SeedGroupWithSecondMemberAsync();
        var days = ValidDays(endTime: "10:20");
        var (scheduleId, _) = await SeedSavedScheduleAsync(groupId, fixture.AccountId, 1, days);

        using var client = fixture.CreateClient();
        using var ownerResponse = await SendReadAsync(
            client, $"/schedules/{scheduleId:D}/working-copy", fixture.SessionId);
        var ownerText = await ownerResponse.Content.ReadAsStringAsync();
        Assert.True(ownerResponse.StatusCode == HttpStatusCode.OK, ownerText);
        using var ownerBody = JsonDocument.Parse(ownerText);
        var root = ownerBody.RootElement;
        Assert.Equal(scheduleId, root.GetProperty("scheduleId").GetGuid());
        Assert.Equal(groupId, root.GetProperty("groupId").GetGuid());
        Assert.Equal(1, root.GetProperty("currentRevision").GetInt64());
        Assert.Equal(1, root.GetProperty("savedRevision").GetInt64());
        Assert.True(root.GetProperty("isOwner").GetBoolean());
        Assert.False(root.GetProperty("hasUnsavedChanges").GetBoolean());
        Assert.Equal("10:20", root.GetProperty("days")[0].GetProperty("stops")[0].GetProperty("endTime").GetString());
        Assert.True(ownerResponse.Headers.CacheControl?.NoStore);

        using var memberResponse = await SendReadAsync(
            client, $"/schedules/{scheduleId:D}/working-copy", secondSessionId);
        Assert.Equal(HttpStatusCode.OK, memberResponse.StatusCode);
        using var memberBody = JsonDocument.Parse(await memberResponse.Content.ReadAsStringAsync());
        Assert.False(memberBody.RootElement.GetProperty("isOwner").GetBoolean());

        await using var db = fixture.CreateDbContext();
        Assert.Equal(1, await db.ScheduleRevisions.CountAsync(item => item.ScheduleId == scheduleId));
        Assert.Equal(1, (await db.Schedules.SingleAsync(item => item.ScheduleId == scheduleId)).CurrentRevision);
    }

    [Fact]
    public async Task Working_copy_updates_require_csrf_and_a_canonical_idempotency_key()
    {
        var (scheduleId, _) = await SeedSavedScheduleAsync(fixture.GroupId, fixture.AccountId, 1, ValidDays());
        var body = UpdateBody(1);

        using var client = fixture.CreateClient();
        using var noCsrf = WriteRequest(
            HttpMethod.Put, $"/schedules/{scheduleId:D}/working-copy", body, fixture.SessionId);
        using var csrfResponse = await client.SendAsync(noCsrf);
        Assert.Equal(HttpStatusCode.Forbidden, csrfResponse.StatusCode);
        await AssertProblemCodeAsync(csrfResponse, "security-validation-failed");

        var (csrf, csrfCookie) = await GetCsrfAsync(client);
        using var noKey = WriteRequest(
            HttpMethod.Put, $"/schedules/{scheduleId:D}/working-copy", body, fixture.SessionId, csrf, csrfCookie);
        using var keyResponse = await client.SendAsync(noKey);
        Assert.Equal(HttpStatusCode.BadRequest, keyResponse.StatusCode);
        await AssertProblemCodeAsync(keyResponse, "invalid-idempotency-key");

        using var badKey = WriteRequest(
            HttpMethod.Put, $"/schedules/{scheduleId:D}/working-copy", body,
            fixture.SessionId, csrf, csrfCookie, Guid.NewGuid(), "not-a-uuid");
        using var badKeyResponse = await client.SendAsync(badKey);
        Assert.Equal(HttpStatusCode.BadRequest, badKeyResponse.StatusCode);
        await AssertProblemCodeAsync(badKeyResponse, "invalid-idempotency-key");

        await using var db = fixture.CreateDbContext();
        Assert.Equal(1, await db.ScheduleRevisions.CountAsync(item => item.ScheduleId == scheduleId));
    }

    [Fact]
    public async Task Working_copy_updates_reject_structural_limits_without_writing()
    {
        var (scheduleId, _) = await SeedSavedScheduleAsync(fixture.GroupId, fixture.AccountId, 1, ValidDays());
        var oversized = new[]
        {
            new SaveDay("2026-12-14", Enumerable.Range(1, 13)
                .Select(_ => new SaveStop("p001", "09:00", "10:00",
                    [new SaveItem("p001-m1", "traveler-1", 1)]))
                .ToArray())
        };
        using var client = fixture.CreateClient();
        var (csrf, csrfCookie) = await GetCsrfAsync(client);
        using var response = await SendUpdateAsync(
            client, fixture.SessionId, csrf, csrfCookie,
            $"/schedules/{scheduleId:D}/working-copy", UpdateBody(1, oversized));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        await AssertProblemCodeAsync(response, "schedule-too-large");
        await using var db = fixture.CreateDbContext();
        Assert.Equal(1, await db.ScheduleRevisions.CountAsync(item => item.ScheduleId == scheduleId));
    }

    [Fact]
    public async Task Two_members_editing_one_revision_produce_one_success_and_one_conflict_with_latest_snapshot()
    {
        var (groupId, _, secondSessionId) = await SeedGroupWithSecondMemberAsync();
        var (scheduleId, _) = await SeedSavedScheduleAsync(groupId, fixture.AccountId, 1, ValidDays());
        var winnerDays = ValidDays(endTime: "10:20");
        var loserDays = ValidDays(endTime: "10:40");

        using var client = fixture.CreateClient();
        var (ownerCsrf, ownerCsrfCookie) = await GetCsrfAsync(client);
        var (memberCsrf, memberCsrfCookie) = await GetCsrfAsync(client);

        using var winner = await SendUpdateAsync(
            client, fixture.SessionId, ownerCsrf, ownerCsrfCookie,
            $"/schedules/{scheduleId:D}/working-copy", UpdateBody(1, winnerDays));
        var winnerText = await winner.Content.ReadAsStringAsync();
        Assert.True(winner.StatusCode == HttpStatusCode.OK, winnerText);
        using var winnerBody = JsonDocument.Parse(winnerText);
        Assert.Equal(2, winnerBody.RootElement.GetProperty("revision").GetInt64());
        Assert.Equal(1, winnerBody.RootElement.GetProperty("savedRevision").GetInt64());
        Assert.True(winnerBody.RootElement.GetProperty("hasUnsavedChanges").GetBoolean());
        Assert.False(winnerBody.RootElement.GetProperty("retryReplay").GetBoolean());

        using var loser = await SendUpdateAsync(
            client, secondSessionId, memberCsrf, memberCsrfCookie,
            $"/schedules/{scheduleId:D}/working-copy", UpdateBody(1, loserDays));
        var loserText = await loser.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.Conflict, loser.StatusCode);
        using var conflict = JsonDocument.Parse(loserText);
        var conflictRoot = conflict.RootElement;
        Assert.Equal("working-copy-conflict", conflictRoot.GetProperty("code").GetString());
        Assert.Equal(2, conflictRoot.GetProperty("currentRevision").GetInt64());
        Assert.Equal(1, conflictRoot.GetProperty("savedRevision").GetInt64());
        Assert.Equal("10:20", conflictRoot.GetProperty("days")[0].GetProperty("stops")[0].GetProperty("endTime").GetString());

        await using var db = fixture.CreateDbContext();
        var schedule = await db.Schedules.SingleAsync(item => item.ScheduleId == scheduleId);
        Assert.Equal(2, schedule.CurrentRevision);
        Assert.Equal(1, schedule.SavedRevision);
        Assert.Equal(2, await db.ScheduleRevisions.CountAsync(item => item.ScheduleId == scheduleId));
        var persisted = await db.ScheduleRevisions.SingleAsync(item => item.ScheduleId == scheduleId && item.Revision == 2);
        var compactOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var storedDays = JsonSerializer.Deserialize<SaveDay[]>(persisted.Days, compactOptions);
        Assert.Equal(JsonSerializer.Serialize(winnerDays, compactOptions),
            JsonSerializer.Serialize(storedDays, compactOptions));
    }

    [Fact]
    public async Task Exact_mutation_retry_replays_original_result_after_later_revisions()
    {
        var (groupId, _, secondSessionId) = await SeedGroupWithSecondMemberAsync();
        var (scheduleId, _) = await SeedSavedScheduleAsync(groupId, fixture.AccountId, 1, ValidDays());
        var firstDays = ValidDays(endTime: "10:20");
        var mutationId = Guid.NewGuid();
        var firstBody = UpdateBody(1, firstDays);

        using var client = fixture.CreateClient();
        var (csrf, csrfCookie) = await GetCsrfAsync(client);
        using var first = await SendUpdateAsync(
            client, fixture.SessionId, csrf, csrfCookie,
            $"/schedules/{scheduleId:D}/working-copy", firstBody, mutationId);
        var firstText = await first.Content.ReadAsStringAsync();
        Assert.True(first.StatusCode == HttpStatusCode.OK, firstText);

        using var later = await SendUpdateAsync(
            client, secondSessionId, csrf, csrfCookie,
            $"/schedules/{scheduleId:D}/working-copy", UpdateBody(2, ValidDays(endTime: "10:40")));
        Assert.Equal(HttpStatusCode.OK, later.StatusCode);

        using var retry = await SendUpdateAsync(
            client, fixture.SessionId, csrf, csrfCookie,
            $"/schedules/{scheduleId:D}/working-copy", firstBody, mutationId);
        var retryText = await retry.Content.ReadAsStringAsync();
        Assert.True(retry.StatusCode == HttpStatusCode.OK, retryText);
        using var retryBody = JsonDocument.Parse(retryText);
        Assert.Equal(2, retryBody.RootElement.GetProperty("revision").GetInt64());
        Assert.True(retryBody.RootElement.GetProperty("retryReplay").GetBoolean());

        using var current = await SendReadAsync(client, $"/schedules/{scheduleId:D}/working-copy", fixture.SessionId);
        using var currentBody = JsonDocument.Parse(await current.Content.ReadAsStringAsync());
        Assert.Equal(3, currentBody.RootElement.GetProperty("currentRevision").GetInt64());
        await using var db = fixture.CreateDbContext();
        Assert.Equal(3, await db.ScheduleRevisions.CountAsync(item => item.ScheduleId == scheduleId));
    }

    [Fact]
    public async Task Reusing_a_mutation_id_for_different_content_conflicts()
    {
        var (scheduleId, _) = await SeedSavedScheduleAsync(fixture.GroupId, fixture.AccountId, 1, ValidDays());
        var mutationId = Guid.NewGuid();
        using var client = fixture.CreateClient();
        var (csrf, csrfCookie) = await GetCsrfAsync(client);
        using var first = await SendUpdateAsync(
            client, fixture.SessionId, csrf, csrfCookie,
            $"/schedules/{scheduleId:D}/working-copy", UpdateBody(1, ValidDays(endTime: "10:20")), mutationId);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        using var different = await SendUpdateAsync(
            client, fixture.SessionId, csrf, csrfCookie,
            $"/schedules/{scheduleId:D}/working-copy", UpdateBody(1, ValidDays(endTime: "10:40")), mutationId);
        Assert.Equal(HttpStatusCode.Conflict, different.StatusCode);
        await AssertProblemCodeAsync(different, "idempotency-key-reused");

        await using var db = fixture.CreateDbContext();
        Assert.Equal(2, await db.ScheduleRevisions.CountAsync(item => item.ScheduleId == scheduleId));
        Assert.Equal(2, (await db.Schedules.SingleAsync(item => item.ScheduleId == scheduleId)).CurrentRevision);
    }

    [Fact]
    public async Task Nonowner_save_and_unacknowledged_pin_removal_are_rejected_without_state_change()
    {
        var (groupId, _, secondSessionId) = await SeedGroupWithSecondMemberAsync();
        var (scheduleId, _) = await SeedSavedScheduleAsync(groupId, fixture.AccountId, 1, ValidDays());

        using var client = fixture.CreateClient();
        var (csrf, csrfCookie) = await GetCsrfAsync(client);

        using var nonownerSave = WriteRequest(
            HttpMethod.Post, $"/schedules/{scheduleId:D}/save", await SaveBodyAsync(scheduleId, 1),
            secondSessionId, csrf, csrfCookie, Guid.NewGuid());
        using var saveResponse = await client.SendAsync(nonownerSave);
        Assert.Equal(HttpStatusCode.Forbidden, saveResponse.StatusCode);
        await AssertProblemCodeAsync(saveResponse, "not-schedule-owner");

        using var pinRemoval = await SendUpdateAsync(
            client, secondSessionId, csrf, csrfCookie,
            $"/schedules/{scheduleId:D}/working-copy",
            UpdateBody(1, ValidDays(), ["p001"], pinRemovalAcknowledged: false));
        Assert.Equal(HttpStatusCode.Forbidden, pinRemoval.StatusCode);
        await AssertProblemCodeAsync(pinRemoval, "pin-removal-not-acknowledged");

        await using var db = fixture.CreateDbContext();
        var schedule = await db.Schedules.SingleAsync(item => item.ScheduleId == scheduleId);
        Assert.Equal(1, schedule.CurrentRevision);
        Assert.Equal(1, schedule.SavedRevision);
        Assert.Equal(1, await db.ScheduleRevisions.CountAsync(item => item.ScheduleId == scheduleId));
    }

    [Fact]
    public async Task Owner_publishes_the_latest_working_revision_and_revisions_stay_monotonic()
    {
        var (groupId, _, secondSessionId) = await SeedGroupWithSecondMemberAsync();
        var (scheduleId, _) = await SeedSavedScheduleAsync(groupId, fixture.AccountId, 1, ValidDays());
        var workingDays = ValidDays(endTime: "10:20");

        using var client = fixture.CreateClient();
        var (csrf, csrfCookie) = await GetCsrfAsync(client);
        using var update = await SendUpdateAsync(
            client, fixture.SessionId, csrf, csrfCookie,
            $"/schedules/{scheduleId:D}/working-copy", UpdateBody(1, workingDays));
        var updateText = await update.Content.ReadAsStringAsync();
        Assert.True(update.StatusCode == HttpStatusCode.OK, updateText);

        using var saveRequest = WriteRequest(
            HttpMethod.Post, $"/schedules/{scheduleId:D}/save", await SaveBodyAsync(scheduleId, 2),
            fixture.SessionId, csrf, csrfCookie, Guid.NewGuid());
        using var saveResponse = await client.SendAsync(saveRequest);
        var saveText = await saveResponse.Content.ReadAsStringAsync();
        Assert.True(saveResponse.StatusCode == HttpStatusCode.OK, saveText);
        using var saveBody = JsonDocument.Parse(saveText);
        Assert.Equal(2, saveBody.RootElement.GetProperty("revision").GetInt64());
        Assert.Equal(2, saveBody.RootElement.GetProperty("savedRevision").GetInt64());

        using var nextEdit = await SendUpdateAsync(
            client, secondSessionId, csrf, csrfCookie,
            $"/schedules/{scheduleId:D}/working-copy", UpdateBody(2, ValidDays(endTime: "10:40")));
        var nextText = await nextEdit.Content.ReadAsStringAsync();
        Assert.True(nextEdit.StatusCode == HttpStatusCode.OK, nextText);
        using var nextBody = JsonDocument.Parse(nextText);
        Assert.Equal(3, nextBody.RootElement.GetProperty("revision").GetInt64());
        Assert.Equal(2, nextBody.RootElement.GetProperty("savedRevision").GetInt64());
        Assert.True(nextBody.RootElement.GetProperty("hasUnsavedChanges").GetBoolean());

        await using var db = fixture.CreateDbContext();
        var schedule = await db.Schedules.SingleAsync(item => item.ScheduleId == scheduleId);
        Assert.Equal(3, schedule.CurrentRevision);
        Assert.Equal(2, schedule.SavedRevision);
    }

    [Fact]
    public async Task Business_invalid_working_copy_does_not_replace_the_previous_saved_version()
    {
        var (scheduleId, _) = await SeedSavedScheduleAsync(fixture.GroupId, fixture.AccountId, 1, ValidDays());
        var invalidDays = ValidDays(placeId: "p999");

        using var client = fixture.CreateClient();
        var (csrf, csrfCookie) = await GetCsrfAsync(client);
        using var update = await SendUpdateAsync(
            client, fixture.SessionId, csrf, csrfCookie,
            $"/schedules/{scheduleId:D}/working-copy", UpdateBody(1, invalidDays));
        var updateText = await update.Content.ReadAsStringAsync();
        Assert.True(update.StatusCode == HttpStatusCode.OK, updateText);

        using var saveRequest = WriteRequest(
            HttpMethod.Post, $"/schedules/{scheduleId:D}/save", await SaveBodyAsync(scheduleId, 2),
            fixture.SessionId, csrf, csrfCookie, Guid.NewGuid());
        using var saveResponse = await client.SendAsync(saveRequest);
        var saveText = await saveResponse.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.UnprocessableEntity, saveResponse.StatusCode);
        await AssertProblemCodeAsync(saveResponse, "invalid-schedule");
        Assert.Contains("V1", saveText);

        await using var db = fixture.CreateDbContext();
        var schedule = await db.Schedules.SingleAsync(item => item.ScheduleId == scheduleId);
        Assert.Equal(1, schedule.SavedRevision);
        Assert.Equal(2, schedule.CurrentRevision);
        var working = await db.ScheduleRevisions.SingleAsync(item => item.ScheduleId == scheduleId && item.Revision == 2);
        var compactOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var storedDays = JsonSerializer.Deserialize<SaveDay[]>(working.Days, compactOptions);
        Assert.Equal(JsonSerializer.Serialize(invalidDays, compactOptions),
            JsonSerializer.Serialize(storedDays, compactOptions));
    }

    [Fact]
    public async Task Working_edit_committed_before_save_completion_makes_the_older_save_conflict()
    {
        var (groupId, _, secondSessionId) = await SeedGroupWithSecondMemberAsync();
        var (scheduleId, _) = await SeedSavedScheduleAsync(groupId, fixture.AccountId, 1, ValidDays());
        var saveBody = await SaveBodyAsync(scheduleId, 1);

        using var client = fixture.CreateClient();
        var (csrf, csrfCookie) = await GetCsrfAsync(client);
        using var collaboratorUpdate = await SendUpdateAsync(
            client, secondSessionId, csrf, csrfCookie,
            $"/schedules/{scheduleId:D}/working-copy", UpdateBody(1, ValidDays(endTime: "10:20")));
        Assert.Equal(HttpStatusCode.OK, collaboratorUpdate.StatusCode);

        using var staleSave = WriteRequest(
            HttpMethod.Post, $"/schedules/{scheduleId:D}/save", saveBody,
            fixture.SessionId, csrf, csrfCookie, Guid.NewGuid());
        using var response = await client.SendAsync(staleSave);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var conflict = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var allowedCodes = new[] { "revision-conflict", "draft-changed", "working-copy-conflict" };
        Assert.True(
            allowedCodes.Contains(conflict.RootElement.GetProperty("code").GetString()),
            await response.Content.ReadAsStringAsync());

        await using var db = fixture.CreateDbContext();
        var schedule = await db.Schedules.SingleAsync(item => item.ScheduleId == scheduleId);
        Assert.Equal(1, schedule.SavedRevision);
        Assert.Equal(2, schedule.CurrentRevision);
    }

    [Fact]
    public async Task Update_attempts_are_bounded_per_member_and_schedule()
    {
        var (scheduleId, _) = await SeedSavedScheduleAsync(fixture.GroupId, fixture.AccountId, 1, ValidDays());
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var host = fixture.CreateHost(clock);
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = false
        });
        var (csrf, csrfCookie) = await GetCsrfAsync(client);
        var path = $"/schedules/{scheduleId:D}/working-copy";

        for (var attempt = 0; attempt < 60; attempt++)
        {
            using var response = await SendUpdateAsync(
                client, fixture.SessionId, csrf, csrfCookie, path,
                UpdateBody(1), Guid.NewGuid());
            if (attempt == 0)
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            else
                Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        using var limited = await SendUpdateAsync(
            client, fixture.SessionId, csrf, csrfCookie, path, UpdateBody(1), Guid.NewGuid());
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        await AssertProblemCodeAsync(limited, "update-rate-limit-exceeded");

        clock.Advance(TimeSpan.FromMinutes(1));
        using var nextWindow = await SendUpdateAsync(
            client, fixture.SessionId, csrf, csrfCookie, path, UpdateBody(1), Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Conflict, nextWindow.StatusCode);

        await using var db = fixture.CreateDbContext();
        Assert.Equal(2, await db.ScheduleRevisions.CountAsync(item => item.ScheduleId == scheduleId));
    }

    [Fact]
    public async Task Planner_list_keeps_a_saved_plan_visible_with_published_content_after_working_edits()
    {
        var (groupId, _, secondSessionId) = await SeedGroupWithSecondMemberAsync();
        var savedDays = ValidDays(endTime: "10:00");
        var workingDays = ValidDays(endTime: "10:50", placeId: "p002");
        var (scheduleId, _) = await SeedSavedScheduleAsync(groupId, fixture.AccountId, 1, savedDays);

        using var client = fixture.CreateClient();
        var (csrf, csrfCookie) = await GetCsrfAsync(client);
        using var update = await SendUpdateAsync(
            client, fixture.SessionId, csrf, csrfCookie,
            $"/schedules/{scheduleId:D}/working-copy", UpdateBody(1, workingDays));
        var updateText = await update.Content.ReadAsStringAsync();
        Assert.True(update.StatusCode == HttpStatusCode.OK, updateText);

        using var response = await SendReadAsync(client, "/planner", secondSessionId);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, text);
        using var body = JsonDocument.Parse(text);
        var item = body.RootElement.GetProperty("items").EnumerateArray()
            .Single(entry => entry.GetProperty("scheduleId").GetGuid() == scheduleId);
        Assert.True(item.GetProperty("isSaved").GetBoolean());
        Assert.Equal(1, item.GetProperty("revision").GetInt64());
        Assert.Equal(1, item.GetProperty("savedRevision").GetInt64());
        Assert.True(item.GetProperty("hasUnsavedChanges").GetBoolean());
        Assert.Equal(1, item.GetProperty("stopCount").GetInt32());

        await using var db = fixture.CreateDbContext();
        var published = await db.ScheduleRevisions
            .SingleAsync(entry => entry.ScheduleId == scheduleId && entry.Revision == 1);
        Assert.DoesNotContain("p002", published.Days);
    }

    // -- helpers ---------------------------------------------------------
    private static SaveDay[] ValidDays(string endTime = "10:00", string placeId = "p001")
        => [new SaveDay("2026-12-14", [new SaveStop(placeId, "09:00", endTime,
            [new SaveItem("p001-m1", "traveler-1", 1)])])];

    private static string UpdateBody(
        long expectedRevision,
        SaveDay[]? days = null,
        string[]? removedPinnedPlaceIds = null,
        bool pinRemovalAcknowledged = false)
        => JsonSerializer.Serialize(new
        {
            expectedRevision,
            days = days ?? ValidDays(),
            removedPinnedPlaceIds = removedPinnedPlaceIds ?? Array.Empty<string>(),
            pinRemovalAcknowledged
        }, JsonSerializerOptions.Web);

    private async Task<string> SaveBodyAsync(Guid scheduleId, long revision)
    {
        await using var db = fixture.CreateDbContext();
        var daysJson = await db.ScheduleRevisions
            .Where(item => item.ScheduleId == scheduleId && item.Revision == revision)
            .Select(item => item.Days)
            .SingleAsync();
        var days = JsonSerializer.Deserialize<SaveDay[]>(daysJson, JsonSerializerOptions.Web)!;
        return JsonSerializer.Serialize(new
        {
            revision,
            days,
            removedPinnedPlaceIds = Array.Empty<string>()
        }, JsonSerializerOptions.Web);
    }

    private async Task<(Guid ScheduleId, Guid PlanningSessionId)> SeedSavedScheduleAsync(
        Guid groupId, Guid ownerId, long? savedRevision, SaveDay[] days)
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
            FirstSavedAt = savedRevision is null ? null : DateTimeOffset.UtcNow,
            Members = members.Select((accountId, index) => new PlanningMember
            {
                PlanningSessionId = Guid.Empty,
                AccountId = accountId,
                TravelerAlias = $"traveler-{index + 1}",
                CapVnd = 500_000
            }).ToArray()
        };
        var daysJson = JsonSerializer.Serialize(days, JsonSerializerOptions.Web);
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
            Days = daysJson,
            RemovedPinnedPlaceIds = "[]",
            ContentHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(daysJson))),
            EditedByAccountId = ownerId,
            SavedAt = savedRevision is null ? null : DateTimeOffset.UtcNow,
            SavedEvidence = savedRevision is null ? null : JsonSerializer.Serialize(new
            {
                groupTotalVnd = 0L,
                members = Array.Empty<object>(),
                caps = new Dictionary<string, long>(),
                planningSessionTotalVnd = 1_000_000L
            }, JsonSerializerOptions.Web)
        });
        await db.SaveChangesAsync();
        return (schedule.ScheduleId, plan.PlanningSessionId);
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
            Name = $"F8 shared {groupId:N}",
            TotalBudgetVnd = 1_000_000
        });
        db.GroupMemberships.AddRange(
            new GroupMembership { GroupId = groupId, AccountId = fixture.AccountId, CapVnd = 500_000 },
            new GroupMembership { GroupId = groupId, AccountId = secondAccountId, CapVnd = 500_000 });
        db.Users.Add(new User
        {
            Id = secondAccountId,
            UserName = $"f8-{secondAccountId:N}",
            NormalizedUserName = $"F8-{secondAccountId:N}".ToUpperInvariant(),
            Email = $"f8-{secondAccountId:N}@example.test",
            NormalizedEmail = $"F8-{secondAccountId:N}@EXAMPLE.TEST",
            PasswordHash = "synthetic-fixture-not-a-login",
            DisplayName = "F8 collaborator",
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
        var membership = await db.GroupMemberships.SingleAsync(
            item => item.GroupId == groupId && item.AccountId == accountId);
        db.GroupMemberships.Remove(membership);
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

    private static Task<HttpResponseMessage> SendReadAsync(HttpClient client, string path, Guid sessionId)
        => client.SendAsync(ReadRequest(path, sessionId));

    private static Task<HttpResponseMessage> SendUpdateAsync(
        HttpClient client,
        Guid sessionId,
        string csrf,
        string csrfCookie,
        string path,
        string body,
        Guid? mutationId = null)
        => client.SendAsync(WriteRequest(
            HttpMethod.Put, path, body, sessionId, csrf, csrfCookie, mutationId ?? Guid.NewGuid()));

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
        Guid? mutationId = null,
        string? rawIdempotencyKey = null)
    {
        var request = new HttpRequestMessage(method, path) { Content = Json(body) };
        request.Headers.Add("Cookie", csrfCookie is null
            ? $"session_id={sessionId:N}"
            : $"session_id={sessionId:N}; {csrfCookie}");
        if (csrf is not null)
            request.Headers.Add("X-CSRF-TOKEN", csrf);
        var key = rawIdempotencyKey ?? mutationId?.ToString("D");
        if (key is not null)
            request.Headers.Add("Idempotency-Key", key);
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
