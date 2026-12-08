using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using AITravelPlanner.Domain.Places;

namespace AITravelPlanner.ContractTests;

public sealed class Feature1PlacesHttpContractTests
{
    private const string InvalidQuery = "urn:travel-planner:problem:invalid-query";
    private const string NotAcceptable = "urn:travel-planner:problem:not-acceptable";
    private const string NotFound = "urn:travel-planner:problem:not-found";
    private const string CatalogUnavailable = "urn:travel-planner:problem:catalog-unavailable";

    [Fact]
    public async Task List_returns_source_ids_and_keeps_public_incomplete_places_browsable()
    {
        var catalog = CreateCatalog(
            ReferenceFixture.Valid(1, "Complete Cafe", "cafe", "q1"),
            ReferenceFixture.Valid(2, "Incomplete Cafe", "cafe", "q3") with
            {
                OpeningHours = null,
                Menu = null
            },
            ReferenceFixture.Valid(3, "Private Cafe", "cafe", "q1") with
            {
                Private = true
            });
        using var host = new PlacesTestHost(catalog);
        using var client = host.CreateHttpsClient();

        using var response = await client.GetAsync("/places");
        AssertSuccessHeaders(response);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var body = await ReadBodyAsync(response);
        var root = body.RootElement;
        AssertPage(root, 1, 10, 2, 1);
        var items = root.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(2, items.Length);
        AssertSourceId(items[0], "p001");
        AssertSourceId(items[1], "p002");

        AssertSummary(items[0]);
        Assert.True(items[0].GetProperty("planningEligibility").GetProperty("eligible").GetBoolean());
        Assert.Empty(items[0].GetProperty("planningEligibility").GetProperty("reasons").EnumerateArray());

        AssertSummary(items[1]);
        var incompleteEligibility = items[1].GetProperty("planningEligibility");
        Assert.False(incompleteEligibility.GetProperty("eligible").GetBoolean());
        var reasons = incompleteEligibility.GetProperty("reasons")
            .EnumerateArray()
            .Select(reason => reason.GetString())
            .ToArray();
        Assert.Contains("missing-opening-hours", reasons);
        Assert.Contains("missing-menu", reasons);
        Assert.Equal(1, catalog.Reads);
    }

    [Fact]
    public async Task List_filters_planning_eligibility_only_when_true()
    {
        var catalog = CreateCatalog(
            ReferenceFixture.Valid(1, "Complete Cafe", "cafe", "q1"),
            ReferenceFixture.Valid(2, "Incomplete Cafe", "cafe", "q3") with
            {
                OpeningHours = null
            });
        using var host = new PlacesTestHost(catalog);
        using var client = host.CreateHttpsClient();

        using var response = await client.GetAsync("/places?planningEligible=true");
        AssertSuccessHeaders(response);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using (var body = await ReadBodyAsync(response))
        {
            var root = body.RootElement;
            AssertPage(root, 1, 10, 1, 1);
            AssertSourceId(Assert.Single(root.GetProperty("items").EnumerateArray()), "p001");
        }

        using var invalid = await client.GetAsync("/places?planningEligible=false");
        using var problem = await AssertProblemAsync(
            invalid,
            HttpStatusCode.BadRequest,
            InvalidQuery,
            "/places");
        AssertErrorKeys(problem.RootElement, "planningEligible");
    }

    [Fact]
    public async Task List_applies_exact_category_filter_before_pagination()
    {
        var catalog = CreateCatalog(
            ReferenceFixture.Valid(4, "Cafe Four", "cafe", "q3"),
            ReferenceFixture.Valid(1, "Cafe One", "cafe", "q1"),
            ReferenceFixture.Valid(2, "Attraction Two", "attraction", "q1"));
        using var host = new PlacesTestHost(catalog);
        using var client = host.CreateHttpsClient();

        using var response = await client.GetAsync("/places?category=cafe&page=2&pageSize=1");
        AssertSuccessHeaders(response);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadBodyAsync(response);
        var root = body.RootElement;
        AssertPage(root, 2, 1, 2, 2);
        AssertSourceId(Assert.Single(root.GetProperty("items").EnumerateArray()), "p004");
        Assert.Equal(1, catalog.Reads);
    }

    [Fact]
    public async Task List_accepts_all_filters_and_a_multi_day_window_with_an_empty_catalog()
    {
        var catalog = new FakeCatalog { Places = [] };
        using var host = new PlacesTestHost(catalog);
        using var client = host.CreateHttpsClient();
        var district = Uri.EscapeDataString("Quận 1");
        var query = "?page=1&pageSize=5&category=cafe"
            + $"&district={district}&priceLevel=2&planningEligible=true"
            + "&visitStart=2026-12-01T10:00%2B07:00"
            + "&visitEnd=2027-01-15T10:00%2B07:00";

        using var response = await client.GetAsync("/places" + query);
        AssertSuccessHeaders(response);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadBodyAsync(response);
        AssertPage(body.RootElement, 1, 5, 0, 0);
        Assert.Empty(body.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(1, catalog.Reads);
    }

    [Fact]
    public async Task List_groups_unknown_query_keys_under_a_fixed_key_without_echoing_input()
    {
        var catalog = new FakeCatalog { ThrowOnRead = true };
        using var host = new PlacesTestHost(catalog);
        using var client = host.CreateHttpsClient();

        using var response = await client.GetAsync("/places?privateFilter=secret-value");
        using var problem = await AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            InvalidQuery,
            "/places");

        AssertErrorKeys(problem.RootElement, "query");
        var content = problem.RootElement.GetRawText();
        Assert.DoesNotContain("privateFilter", content, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-value", content, StringComparison.Ordinal);
        Assert.Equal(0, catalog.Reads);
    }

    [Fact]
    public async Task Filters_returns_public_options_and_all_four_price_levels()
    {
        var catalog = CreateCatalog(
            ReferenceFixture.Valid(1, "Cafe", "cafe", "Quận 1"),
            ReferenceFixture.Valid(2, "Museum", "museum", "Quận 3") with
            {
                OpeningHours = null,
                Menu = null
            },
            ReferenceFixture.Valid(3, "Private Restaurant", "restaurant", "Quận 3") with
            {
                Private = true
            });
        using var host = new PlacesTestHost(catalog);
        using var client = host.CreateHttpsClient();

        using var response = await client.GetAsync("/places/filters");
        AssertSuccessHeaders(response);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadBodyAsync(response);
        var root = body.RootElement;

        var categories = root.GetProperty("categories").EnumerateArray().ToArray();
        Assert.Equal(new[] { "cafe", "museum" },
            categories.Select(option => option.GetProperty("value").GetString()).ToArray());
        Assert.All(categories, AssertFilterOption);

        var districts = root.GetProperty("districts").EnumerateArray().ToArray();
        Assert.Equal(new[] { "Quận 1", "Quận 3" },
            districts.Select(option => option.GetProperty("value").GetString()).ToArray());
        Assert.All(districts, AssertFilterOption);

        var levels = root.GetProperty("priceLevels").EnumerateArray().ToArray();
        Assert.Equal(new[] { 1, 2, 3, 4 },
            levels.Select(option => option.GetProperty("value").GetInt32()).ToArray());
        Assert.All(levels, AssertFilterOption);
        Assert.Equal(1, catalog.Reads);
    }

    [Fact]
    public async Task Filters_returns_empty_dynamic_options_but_keeps_fixed_price_levels()
    {
        var catalog = new FakeCatalog { Places = [] };
        using var host = new PlacesTestHost(catalog);
        using var client = host.CreateHttpsClient();

        using var response = await client.GetAsync("/places/filters");
        AssertSuccessHeaders(response);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadBodyAsync(response);

        Assert.Empty(body.RootElement.GetProperty("categories").EnumerateArray());
        Assert.Empty(body.RootElement.GetProperty("districts").EnumerateArray());
        Assert.Equal(new[] { 1, 2, 3, 4 },
            body.RootElement.GetProperty("priceLevels")
                .EnumerateArray()
                .Select(option => option.GetProperty("value").GetInt32())
                .ToArray());
    }

    [Theory]
    [InlineData("/places/filters", "/places/filters")]
    [InlineData("/places/p001", "/places/p001")]
    public async Task Filter_and_detail_endpoints_reject_any_query_before_catalog_access(
        string requestPath,
        string instance)
    {
        var catalog = new FakeCatalog { ThrowOnRead = true };
        using var host = new PlacesTestHost(catalog);
        using var client = host.CreateHttpsClient();

        using var response = await client.GetAsync(requestPath + "?privateFilter=secret-value");
        using var problem = await AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            InvalidQuery,
            instance);

        AssertErrorKeys(problem.RootElement, "query");
        Assert.DoesNotContain("privateFilter", problem.RootElement.GetRawText());
        Assert.DoesNotContain("secret-value", problem.RootElement.GetRawText());
        Assert.Equal(0, catalog.Reads);
    }

    [Fact]
    public async Task Detail_returns_complete_public_data_for_a_source_id()
    {
        var catalog = CreateCatalog(ReferenceFixture.Valid(1, "Complete Cafe", "cafe", "q1"));
        using var host = new PlacesTestHost(catalog);
        using var client = host.CreateHttpsClient();

        using var response = await client.GetAsync("/places/p001");
        AssertSuccessHeaders(response);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadBodyAsync(response);
        var detail = body.RootElement;

        AssertSummary(detail);
        AssertSourceId(detail, "p001");
        AssertCoordinates(detail.GetProperty("coordinates"));
        AssertOpeningHours(detail.GetProperty("openingHours"));
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("openingHoursNote").ValueKind);
        Assert.NotEmpty(detail.GetProperty("menuItems").EnumerateArray());
        foreach (var item in detail.GetProperty("menuItems").EnumerateArray())
        {
            Assert.Equal(JsonValueKind.String, item.GetProperty("id").ValueKind);
            Assert.Equal(JsonValueKind.String, item.GetProperty("name").ValueKind);
            Assert.Contains(item.GetProperty("kind").GetString(),
                new[] { "ticket", "food", "drink", "service" });
            Assert.True(item.GetProperty("priceVnd").GetInt64() >= 0);
        }

        Assert.Empty(detail.GetProperty("photos").EnumerateArray());
        Assert.Equal(JsonValueKind.Array, detail.GetProperty("interests").ValueKind);
        Assert.NotEmpty(detail.GetProperty("sources").EnumerateArray());
        foreach (var source in detail.GetProperty("sources").EnumerateArray())
        {
            Assert.Equal(JsonValueKind.String, source.GetProperty("url").ValueKind);
            Assert.Equal(JsonValueKind.Array, source.GetProperty("covers").ValueKind);
        }

        Assert.Equal(1, catalog.Reads);
    }

    [Fact]
    public async Task Detail_returns_public_incomplete_data_with_reasons()
    {
        var catalog = CreateCatalog(
            ReferenceFixture.Valid(2, "Incomplete Cafe", "cafe", "q3") with
            {
                OpeningHours = null,
                Menu = null
            });
        using var host = new PlacesTestHost(catalog);
        using var client = host.CreateHttpsClient();

        using var response = await client.GetAsync("/places/p002");
        AssertSuccessHeaders(response);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadBodyAsync(response);
        var detail = body.RootElement;

        AssertSourceId(detail, "p002");
        Assert.False(detail.GetProperty("planningEligibility").GetProperty("eligible").GetBoolean());
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("openingHours").ValueKind);
        Assert.Empty(detail.GetProperty("menuItems").EnumerateArray());
        var reasons = detail.GetProperty("planningEligibility").GetProperty("reasons")
            .EnumerateArray()
            .Select(reason => reason.GetString())
            .ToArray();
        Assert.Contains("missing-opening-hours", reasons);
        Assert.Contains("missing-menu", reasons);
    }

    [Fact]
    public async Task Detail_uses_the_same_nondisclosing_problem_for_unknown_and_private_ids()
    {
        var catalog = CreateCatalog(
            ReferenceFixture.Valid(2, "Private Cafe", "cafe", "q1") with
            {
                Private = true
            });
        using var host = new PlacesTestHost(catalog);
        using var client = host.CreateHttpsClient();

        using var unknownResponse = await client.GetAsync("/places/p999");
        using var unknownProblem = await AssertProblemAsync(
            unknownResponse,
            HttpStatusCode.NotFound,
            NotFound,
            "/places/p999");
        using var privateResponse = await client.GetAsync("/places/p002");
        using var privateProblem = await AssertProblemAsync(
            privateResponse,
            HttpStatusCode.NotFound,
            NotFound,
            "/places/p002");

        Assert.Equal(
            unknownProblem.RootElement.GetProperty("title").GetString(),
            privateProblem.RootElement.GetProperty("title").GetString());
        Assert.Equal(
            unknownProblem.RootElement.GetProperty("detail").GetString(),
            privateProblem.RootElement.GetProperty("detail").GetString());
        Assert.Equal(2, catalog.Reads);
    }

    [Theory]
    [InlineData("/places?privateFilter=secret-value", "/places")]
    [InlineData("/places/filters?privateFilter=secret-value", "/places/filters")]
    [InlineData("/places/p001?privateFilter=secret-value", "/places/p001")]
    public async Task Unsupported_accept_returns_406_before_query_validation_or_catalog_access(
        string requestPath,
        string instance)
    {
        var catalog = new FakeCatalog { ThrowOnRead = true };
        using var host = new PlacesTestHost(catalog);
        using var client = host.CreateHttpsClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, requestPath);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/plain"));

        using var response = await client.SendAsync(request);
        using var problem = await AssertProblemAsync(
            response,
            HttpStatusCode.NotAcceptable,
            NotAcceptable,
            instance);

        AssertNoErrorDictionary(problem.RootElement);
        Assert.Equal(0, catalog.Reads);
    }

    [Theory]
    [InlineData("/places")]
    [InlineData("/places/filters")]
    [InlineData("/places/p001")]
    public async Task Catalog_read_failure_returns_503_not_an_empty_success(string path)
    {
        var catalog = new FakeCatalog { ThrowOnRead = true };
        using var host = new PlacesTestHost(catalog);
        using var client = host.CreateHttpsClient();

        using var response = await client.GetAsync(path);
        using var problem = await AssertProblemAsync(
            response,
            HttpStatusCode.ServiceUnavailable,
            CatalogUnavailable,
            path);

        AssertNoErrorDictionary(problem.RootElement);
        Assert.Equal(1, catalog.Reads);
    }

    private static FakeCatalog CreateCatalog(params Place[] places)
        => new() { Places = places };

    private static void AssertSuccessHeaders(HttpResponseMessage response)
    {
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    private static async Task<JsonDocument> ReadBodyAsync(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync());

    private static void AssertPage(
        JsonElement root,
        int page,
        int pageSize,
        int totalItems,
        int totalPages)
    {
        Assert.Equal(JsonValueKind.Object, root.ValueKind);
        Assert.Equal(JsonValueKind.Array, root.GetProperty("items").ValueKind);
        Assert.Equal(page, root.GetProperty("page").GetInt32());
        Assert.Equal(pageSize, root.GetProperty("pageSize").GetInt32());
        Assert.Equal(totalItems, root.GetProperty("totalItems").GetInt32());
        Assert.Equal(totalPages, root.GetProperty("totalPages").GetInt32());
    }

    private static void AssertSummary(JsonElement place)
    {
        Assert.Equal(JsonValueKind.String, place.GetProperty("id").ValueKind);
        Assert.StartsWith("p", place.GetProperty("id").GetString());
        AssertString(place, "name");
        AssertStringOrNull(place, "nameEn");
        AssertString(place, "category");
        AssertString(place, "categoryLabel");
        AssertString(place, "district");
        AssertString(place, "address");
        AssertString(place, "description");
        AssertNumberOrNull(place, "priceLevel");
        AssertNumberOrNull(place, "ticketPriceVnd");
        AssertStringOrNull(place, "indoorOutdoor");
        AssertNumberOrNull(place, "typicalDurationMin");
        Assert.Equal(JsonValueKind.Null, place.GetProperty("thumbnail").ValueKind);

        var eligibility = place.GetProperty("planningEligibility");
        Assert.True(eligibility.GetProperty("eligible").ValueKind
            is JsonValueKind.True or JsonValueKind.False);
        Assert.Equal(JsonValueKind.Array, eligibility.GetProperty("reasons").ValueKind);
    }

    private static void AssertFilterOption(JsonElement option)
    {
        Assert.True(option.TryGetProperty("value", out var value));
        Assert.True(value.ValueKind is JsonValueKind.String or JsonValueKind.Number);
        AssertString(option, "label");
    }

    private static void AssertCoordinates(JsonElement coordinates)
    {
        Assert.Equal(JsonValueKind.Number, coordinates.GetProperty("latitude").ValueKind);
        Assert.Equal(JsonValueKind.Number, coordinates.GetProperty("longitude").ValueKind);
        Assert.Contains(coordinates.GetProperty("precision").GetString(), new[] { "poi", "street" });
    }

    private static void AssertOpeningHours(JsonElement openingHours)
    {
        Assert.Equal(JsonValueKind.Object, openingHours.ValueKind);
        var days = new[] { "mon", "tue", "wed", "thu", "fri", "sat", "sun" };
        Assert.Equal(
            days.OrderBy(name => name, StringComparer.Ordinal),
            openingHours.EnumerateObject()
                .Select(day => day.Name)
                .OrderBy(name => name, StringComparer.Ordinal));
        foreach (var day in days)
        {
            var periods = openingHours.GetProperty(day);
            Assert.Equal(JsonValueKind.Array, periods.ValueKind);
            foreach (var period in periods.EnumerateArray())
            {
                AssertString(period, "opensAt");
                AssertString(period, "closesAt");
            }
        }
    }

    private static void AssertString(JsonElement value, string propertyName)
    {
        Assert.Equal(JsonValueKind.String, value.GetProperty(propertyName).ValueKind);
        Assert.False(string.IsNullOrWhiteSpace(value.GetProperty(propertyName).GetString()));
    }

    private static void AssertStringOrNull(JsonElement value, string propertyName)
        => Assert.True(value.GetProperty(propertyName).ValueKind is JsonValueKind.String or JsonValueKind.Null);

    private static void AssertNumberOrNull(JsonElement value, string propertyName)
        => Assert.True(value.GetProperty(propertyName).ValueKind is JsonValueKind.Number or JsonValueKind.Null);

    private static void AssertSourceId(JsonElement place, string expected)
    {
        var id = place.GetProperty("id");
        Assert.Equal(JsonValueKind.String, id.ValueKind);
        Assert.Equal(expected, id.GetString());
    }

    private static async Task<JsonDocument> AssertProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode status,
        string type,
        string instance)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore);

        var body = await ReadBodyAsync(response);
        var root = body.RootElement;
        Assert.Equal(type, root.GetProperty("type").GetString());
        Assert.Equal((int)status, root.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("title").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("detail").GetString()));
        Assert.Equal(instance, root.GetProperty("instance").GetString());
        return body;
    }

    private static void AssertErrorKeys(JsonElement problem, params string[] expectedKeys)
    {
        var errors = problem.GetProperty("errors");
        Assert.Equal(JsonValueKind.Object, errors.ValueKind);
        Assert.Equal(
            expectedKeys.OrderBy(key => key, StringComparer.Ordinal),
            errors.EnumerateObject().Select(error => error.Name)
                .OrderBy(key => key, StringComparer.Ordinal));
        foreach (var error in errors.EnumerateObject())
        {
            Assert.Equal(JsonValueKind.Array, error.Value.ValueKind);
            Assert.NotEmpty(error.Value.EnumerateArray());
            Assert.All(error.Value.EnumerateArray(), message =>
            {
                Assert.Equal(JsonValueKind.String, message.ValueKind);
                Assert.False(string.IsNullOrWhiteSpace(message.GetString()));
            });
        }
    }

    private static void AssertNoErrorDictionary(JsonElement problem)
        => Assert.False(problem.TryGetProperty("errors", out _));
}
