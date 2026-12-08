using System.Net;
using System.Text.Json;
using AITravelPlanner.Domain.Places;

namespace AITravelPlanner.ContractTests;

public sealed class PlacesHttpContractTests
{
    private const string InvalidQuery = "urn:travel-planner:problem:invalid-query";
    private static readonly string[] ExpectedErrorKeys = ["page", "priceLevel", "query"];

    [Theory]
    [InlineData("?page=1&pageSize=2", "p001,p002", 1, 2, 6, 3)]
    [InlineData("?page=2&pageSize=2", "p003,p004", 2, 2, 6, 3)]
    [InlineData("?page=3&pageSize=2", "p005,p006", 3, 2, 6, 3)]
    [InlineData("?page=4&pageSize=2", "", 4, 2, 6, 3)]
    [InlineData("?page=01&pageSize=01", "p001", 1, 1, 6, 6)]
    [InlineData("?page=100000&pageSize=50", "", 100000, 50, 6, 1)]
    public async Task Pagination_sorts_by_source_id_and_reports_filtered_totals(
        string query,
        string expectedIds,
        int page,
        int pageSize,
        int totalItems,
        int totalPages)
    {
        var catalog = new FakeCatalog { Places = ReferenceFixture.Create() };
        using var host = new PlacesTestHost(catalog);
        using var client = host.CreateHttpsClient();

        using var response = await client.GetAsync("/places" + query);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore);

        using var body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var root = body.RootElement;
        Assert.Equal(page, root.GetProperty("page").GetInt32());
        Assert.Equal(pageSize, root.GetProperty("pageSize").GetInt32());
        Assert.Equal(totalItems, root.GetProperty("totalItems").GetInt32());
        Assert.Equal(totalPages, root.GetProperty("totalPages").GetInt32());
        var actualIds = root.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("id").GetString());
        Assert.Equal(
            expectedIds.Length == 0 ? [] : expectedIds.Split(','),
            actualIds);
        Assert.Equal(1, catalog.Reads);
    }

    public static TheoryData<string, string> InvalidQueries()
    {
        var data = new TheoryData<string, string>
        {
            { "?sort=name", "query" },
            { "?Page=1", "query" },
            { "?=x", "query" },
            { "?page=", "page" },
            { "?page=0", "page" },
            { "?page=100001", "page" },
            { "?page=1&page=2", "page" },
            { "?page=1.0", "page" },
            { "?page=%EF%BC%91", "page" },
            { "?pageSize=51", "pageSize" },
            { "?category=Cafe", "category" },
            { "?category=attraction", "category" },
            { "?district=q1", "district" },
            { "?priceLevel=0", "priceLevel" },
            { "?priceLevel=5", "priceLevel" },
            { "?planningEligible=false", "planningEligible" },
            { "?visitStart=2026-12-01T10:00%2B07:00", "visitEnd" },
            { "?visitEnd=2026-12-01T10:00%2B07:00", "visitStart" },
            { "?visitStart=2026-12-01T10:00Z&visitEnd=2026-12-01T11:00Z", "visitStart,visitEnd" },
            { "?visitStart=2026-12-01T10:00%2B08:00&visitEnd=2026-12-01T11:00%2B08:00", "visitStart,visitEnd" },
            { "?visitStart=2026-12-01T10:00+07:00&visitEnd=2026-12-01T11:00+07:00", "visitStart,visitEnd" },
            { "?visitStart=2026-12-01T10:00%2B07:00&visitEnd=2026-12-01T10:00%2B07:00", "visitStart,visitEnd" }
        };
        return data;
    }

    [Theory]
    [MemberData(nameof(InvalidQueries))]
    public async Task Invalid_query_returns_contract_errors_before_catalog_access(
        string query,
        string expectedKeys)
    {
        var catalog = new FakeCatalog { ThrowOnRead = true };
        using var host = new PlacesTestHost(catalog);
        using var client = host.CreateHttpsClient();

        using var response = await client.GetAsync("/places" + query);
        using var problem = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal(InvalidQuery, problem.RootElement.GetProperty("type").GetString());
        Assert.Equal(400, problem.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("/places", problem.RootElement.GetProperty("instance").GetString());

        var actualKeys = problem.RootElement.GetProperty("errors").EnumerateObject()
            .Select(error => error.Name)
            .OrderBy(key => key, StringComparer.Ordinal);
        var expected = expectedKeys.Split(',').OrderBy(key => key, StringComparer.Ordinal);
        Assert.Equal(expected, actualKeys);
        Assert.Equal(0, catalog.Reads);
    }

    [Fact]
    public async Task Invalid_query_aggregates_known_errors_and_uses_generic_unknown_key()
    {
        const string privateKey = "privateFilter";
        const string privateValue = "secret-value";
        var catalog = new FakeCatalog { ThrowOnRead = true };
        using var host = new PlacesTestHost(catalog);
        using var client = host.CreateHttpsClient();

        using var response = await client.GetAsync(
            $"/places?page=0&priceLevel=5&{privateKey}={privateValue}");
        using var problem = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var root = problem.RootElement;

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            ExpectedErrorKeys,
            root.GetProperty("errors").EnumerateObject()
                .Select(error => error.Name)
                .OrderBy(key => key, StringComparer.Ordinal));
        Assert.DoesNotContain(privateKey, root.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain(privateValue, root.GetRawText(), StringComparison.Ordinal);
        Assert.Equal(0, catalog.Reads);
    }
}
