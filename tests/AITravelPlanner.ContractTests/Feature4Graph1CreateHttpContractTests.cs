using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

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
