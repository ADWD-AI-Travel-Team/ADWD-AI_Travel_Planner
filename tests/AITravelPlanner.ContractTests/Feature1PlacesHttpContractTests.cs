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
    private static readonly string[] ExpectedVisiblePlaceIds =
        ["p001", "p002", "p003", "p004", "p005", "p006"];
    private static readonly string[] ExpectedVisibleCategories = ["cafe", "landmark", "museum"];
    private static readonly string[] ExpectedFilterCategories = ["cafe", "museum"];
    private static readonly string[] ExpectedFilterDistricts = ["Quận 1", "Quận 3"];
    private static readonly int[] ExpectedPriceLevels = [1, 2, 3, 4];
    private static readonly string[] MenuKinds = ["ticket", "food", "drink", "service"];
    private static readonly string[] CoordinatePrecisions = ["poi", "street"];
    private static readonly string[] OpeningDayNames = ["mon", "tue", "wed", "thu", "fri", "sat", "sun"];

    [Fact]
    public async Task List_returns_source_ids_and_keeps_public_incomplete_places_browsable()
    {
        var catalog = CreateCatalog(
            ReferenceFixture.Valid(1, "Complete Cafe", "cafe", "Quận 1"),
            ReferenceFixture.Valid(2, "Incomplete Cafe", "cafe", "Quận 3") with
            {
                OpeningHoursState = CatalogDataState.Missing,
                OpeningHours = null,
                MenuState = CatalogDataState.Missing,
                MenuItems = []
            },
            ReferenceFixture.Valid(3, "Private Cafe", "cafe", "Quận 1") with
            {
                PublicationState = "private"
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
    public async Task List_and_filters_exclude_unpublished_private_inactive_deleted_and_non_hcmc_records()
    {
        var catalog = new FakeCatalog { Places = ReferenceFixture.Create() };
        using var host = new PlacesTestHost(catalog);
        using var client = host.CreateHttpsClient();

        using var listResponse = await client.GetAsync("/places");
        using var listBody = await ReadBodyAsync(listResponse);
        AssertPage(listBody.RootElement, 1, 10, 6, 1);
        var listIds = listBody.RootElement.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("id").GetString())
            .ToArray();
        Assert.Equal(ExpectedVisiblePlaceIds, listIds);

        using var filtersResponse = await client.GetAsync("/places/filters");
        using var filtersBody = await ReadBodyAsync(filtersResponse);
        var categories = filtersBody.RootElement.GetProperty("categories").EnumerateArray()
            .Select(option => option.GetProperty("value").GetString())
            .ToArray();
        Assert.Equal(ExpectedVisibleCategories, categories);
        Assert.Equal(2, catalog.Reads);
    }

    [Fact]
    public async Task List_filters_planning_eligibility_only_when_true()
    {
        var catalog = CreateCatalog(
            ReferenceFixture.Valid(1, "Complete Cafe", "cafe", "Quận 1"),
            ReferenceFixture.Valid(2, "Incomplete Cafe", "cafe", "Quận 3") with
            {
                OpeningHoursState = CatalogDataState.Missing,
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
    public async Task Planning_eligibility_reports_missing_and_invalid_required_data_without_rejecting_optional_gaps()
    {
        var catalog = CreateCatalog(
            ReferenceFixture.Valid(1) with
            {
                TicketPriceVnd = null,
                PriceLevel = null,
                TypicalDurationMin = null,
                Interests = [],
                Photos = []
            },
            ReferenceFixture.Valid(2) with { TicketPriceVnd = -1 },
            ReferenceFixture.Valid(3) with { IndoorOutdoor = "unknown" },
            ReferenceFixture.Valid(4) with { MenuState = CatalogDataState.Invalid },
            ReferenceFixture.Valid(5) with { PlanningRestricted = true },
            ReferenceFixture.Valid(6) with { OpeningHoursState = CatalogDataState.Invalid });
        using var host = new PlacesTestHost(catalog);
        using var client = host.CreateHttpsClient();

        using var response = await client.GetAsync("/places");
        using var body = await ReadBodyAsync(response);
        var items = body.RootElement.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(6, items.Length);
        AssertEligibility(items[0], false, "missing-ticket-price");
        AssertEligibility(items[1], false, "invalid-ticket-price");
        AssertEligibility(items[2], false, "missing-required-data");
        AssertEligibility(items[3], false, "invalid-menu");
        AssertEligibility(items[4], false, "planning-restricted");
        AssertEligibility(items[5], false, "invalid-opening-hours");

        var freeAttraction = ReferenceFixture.Valid(7, "Free Museum", "museum") with
        {
            TicketPriceVnd = 0,
            MenuItems = [new CatalogMenuItem("p007-m1", "Free entry", "ticket", 0)]
        };
        var freeCatalog = CreateCatalog(freeAttraction);
        using var freeHost = new PlacesTestHost(freeCatalog);
        using var freeClient = freeHost.CreateHttpsClient();
        using var freeResponse = await freeClient.GetAsync("/places?planningEligible=true");
        using var freeBody = await ReadBodyAsync(freeResponse);
        AssertEligibility(
            Assert.Single(freeBody.RootElement.GetProperty("items").EnumerateArray()),
            true);
    }

    [Fact]
    public async Task List_applies_exact_category_filter_before_pagination()
    {
        var catalog = CreateCatalog(
            ReferenceFixture.Valid(4, "Cafe Four", "cafe", "Quận 3"),
            ReferenceFixture.Valid(1, "Cafe One", "cafe", "Quận 1"),
            ReferenceFixture.Valid(2, "Landmark Two", "landmark", "Quận 1"));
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
    public async Task Availability_matches_any_positive_overlap_but_not_closed_gaps_or_boundaries()
    {
        var partialOverlap = ReferenceFixture.Valid(1) with
        {
            OpeningHours = ReferenceFixture.Hours(
                (DayOfWeek.Saturday, 9 * 60, 11 * 60),
                (DayOfWeek.Saturday, 14 * 60, 16 * 60))
        };
        var catalog = CreateCatalog(partialOverlap);
        using var host = new PlacesTestHost(catalog);
        using var client = host.CreateHttpsClient();

        await AssertListIdsAsync(
            client,
            "/places?visitStart=2026-12-05T10:30%2B07:00&visitEnd=2026-12-05T12:00%2B07:00",
            "p001");
        await AssertListIdsAsync(
            client,
            "/places?visitStart=2026-12-05T11:30%2B07:00&visitEnd=2026-12-05T13:30%2B07:00");
        await AssertListIdsAsync(
            client,
            "/places?visitStart=2026-12-05T08:00%2B07:00&visitEnd=2026-12-05T09:00%2B07:00");
        await AssertListIdsAsync(
            client,
            "/places?visitStart=2026-12-05T16:00%2B07:00&visitEnd=2026-12-05T17:00%2B07:00");
        Assert.Equal(4, catalog.Reads);
    }

    [Theory]
    [InlineData("2026-12-06T01:00", "2026-12-06T03:00", "p001")]
    [InlineData("2026-12-06T02:00", "2026-12-06T03:00", "")]
    public async Task Availability_carries_overnight_periods_into_the_next_day(
        string start,
        string end,
        string expectedIds)
    {
        var overnight = ReferenceFixture.Valid(1) with
        {
            OpeningHours = ReferenceFixture.Hours((DayOfWeek.Saturday, 17 * 60, 26 * 60))
        };
        var catalog = CreateCatalog(overnight);
        using var host = new PlacesTestHost(catalog);
        using var client = host.CreateHttpsClient();

        var query =
            $"/places?visitStart={Uri.EscapeDataString(start + "+07:00")}"
            + $"&visitEnd={Uri.EscapeDataString(end + "+07:00")}";
        await AssertListIdsAsync(client, query, expectedIds);
    }

    [Fact]
    public async Task Availability_has_no_product_level_window_duration_limit()
    {
        var catalog = CreateCatalog(
            ReferenceFixture.Valid(1) with
            {
                OpeningHours = ReferenceFixture.Hours((DayOfWeek.Monday, 9 * 60, 10 * 60))
            });
        using var host = new PlacesTestHost(catalog);
        using var client = host.CreateHttpsClient();

        await AssertListIdsAsync(
            client,
            "/places?visitStart=2026-12-01T10:00%2B07:00&visitEnd=2026-12-15T10:00%2B07:00",
            "p001");
    }

    [Fact]
    public async Task Availability_excludes_places_with_missing_or_invalid_hours()
    {
        var catalog = CreateCatalog(
            ReferenceFixture.Valid(1) with
            {
                OpeningHoursState = CatalogDataState.Missing,
                OpeningHours = null
            },
            ReferenceFixture.Valid(2) with
            {
                OpeningHoursState = CatalogDataState.Invalid,
                OpeningHours = null
            });
        using var host = new PlacesTestHost(catalog);
        using var client = host.CreateHttpsClient();

        await AssertListIdsAsync(
            client,
            "/places?visitStart=2026-12-05T10:00%2B07:00&visitEnd=2026-12-05T11:00%2B07:00");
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
                OpeningHoursState = CatalogDataState.Missing,
                OpeningHours = null,
                MenuState = CatalogDataState.Missing,
                MenuItems = []
            },
            ReferenceFixture.Valid(3, "Private Restaurant", "restaurant", "Quận 3") with
            {
                PublicationState = "private"
            });
        using var host = new PlacesTestHost(catalog);
        using var client = host.CreateHttpsClient();

        using var response = await client.GetAsync("/places/filters");
        AssertSuccessHeaders(response);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadBodyAsync(response);
        var root = body.RootElement;

        var categories = root.GetProperty("categories").EnumerateArray().ToArray();
        Assert.Equal(ExpectedFilterCategories,
            categories.Select(option => option.GetProperty("value").GetString()).ToArray());
        Assert.All(categories, AssertFilterOption);

        var districts = root.GetProperty("districts").EnumerateArray().ToArray();
        Assert.Equal(ExpectedFilterDistricts,
            districts.Select(option => option.GetProperty("value").GetString()).ToArray());
        Assert.All(districts, AssertFilterOption);

        var levels = root.GetProperty("priceLevels").EnumerateArray().ToArray();
        Assert.Equal(ExpectedPriceLevels,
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
        Assert.Equal(ExpectedPriceLevels,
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
        var catalog = CreateCatalog(ReferenceFixture.Valid(1, "Complete Cafe", "cafe", "Quận 1"));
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
                MenuKinds);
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
            ReferenceFixture.Valid(2, "Incomplete Cafe", "cafe", "Quận 3") with
            {
                OpeningHoursState = CatalogDataState.Missing,
                OpeningHours = null,
                MenuState = CatalogDataState.Missing,
                MenuItems = []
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
            ReferenceFixture.Valid(2, "Private Cafe", "cafe", "Quận 1") with
            {
                PublicationState = "private"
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

    [Fact]
    public async Task Unexpected_catalog_failure_returns_safe_500_problem_details()
    {
        var catalog = new FakeCatalog { ThrowUnexpectedOnRead = true };
        using var host = new PlacesTestHost(catalog);
        using var client = host.CreateHttpsClient();

        using var response = await client.GetAsync("/places");
        using var problem = await AssertProblemAsync(
            response,
            HttpStatusCode.InternalServerError,
            "urn:travel-planner:problem:internal-error",
            "/places");

        Assert.Equal(
            "An unexpected error occurred. Please try again later.",
            problem.RootElement.GetProperty("detail").GetString());
        Assert.DoesNotContain("SECRET_SENTINEL", problem.RootElement.GetRawText());
        Assert.Equal(1, catalog.Reads);
    }

    private static FakeCatalog CreateCatalog(params PlaceCatalogRecord[] places)
        => new() { Places = places };

    private static async Task AssertListIdsAsync(
        HttpClient client,
        string requestPath,
        params string[] expectedIds)
    {
        if (expectedIds.Length == 1 && expectedIds[0].Length == 0)
        {
            expectedIds = [];
        }

        using var response = await client.GetAsync(requestPath);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadBodyAsync(response);
        var ids = body.RootElement.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("id").GetString());
        Assert.Equal(expectedIds, ids);
    }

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

    private static void AssertEligibility(JsonElement place, bool eligible, params string[] reasons)
    {
        var eligibility = place.GetProperty("planningEligibility");
        Assert.Equal(eligible, eligibility.GetProperty("eligible").GetBoolean());
        Assert.Equal(
            reasons.OrderBy(reason => reason, StringComparer.Ordinal),
            eligibility.GetProperty("reasons").EnumerateArray()
                .Select(reason => reason.GetString()!)
                .OrderBy(reason => reason, StringComparer.Ordinal));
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
        Assert.Contains(coordinates.GetProperty("precision").GetString(), CoordinatePrecisions);
    }

    private static void AssertOpeningHours(JsonElement openingHours)
    {
        Assert.Equal(JsonValueKind.Object, openingHours.ValueKind);
        Assert.Equal(
            OpeningDayNames.OrderBy(name => name, StringComparer.Ordinal),
            openingHours.EnumerateObject()
                .Select(day => day.Name)
                .OrderBy(name => name, StringComparer.Ordinal));
        foreach (var day in OpeningDayNames)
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
