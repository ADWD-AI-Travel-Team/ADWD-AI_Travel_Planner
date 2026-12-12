using System.Text.Json;
using System.Globalization;
using AITravelPlanner.Application.Mcp;
using AITravelPlanner.Application.Places;
using AITravelPlanner.Domain.Places;
using Domain.Entities;
using Domain.Shared;
using Infrastructure.Persistence.Contexts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AITravelPlanner.Infrastructure.Mcp;

public sealed class McpToolService(
    AppDbContext dbContext,
    IPlaceCatalog placeCatalog,
    IOptions<McpToolOptions> options,
    IWebHostEnvironment environment) : IMcpToolService
{
    private const int OutdoorRainRiskThresholdPercent = 60;

    private readonly McpToolOptions options = options.Value;
    private readonly string contentRootPath = environment.ContentRootPath;

    async Task<Result> IMcpToolService.RegisterAttemptAsync(
        Guid runId,
        CancellationToken cancellationToken)
    {
        try
        {
            await RegisterAttemptCoreAsync(runId, cancellationToken);
            return Result.Success();
        }
        catch (McpToolError error)
        {
            return Result.Failure(ToDomainError(error));
        }
    }

    public Task<Result<McpProfileResult>> GetProfileAsync(
        Guid runId,
        string member,
        CancellationToken cancellationToken)
        => Task.FromResult(NotImplemented<McpProfileResult>("get_profile"));

    public Task<Result<McpPlaceSearchResult>> SearchPlacesAsync(
        Guid runId,
        McpPlaceSearchRequest request,
        CancellationToken cancellationToken)
        => Task.FromResult(NotImplemented<McpPlaceSearchResult>("search_places"));

    public Task<Result<McpMenuResult>> GetMenuAsync(
        Guid runId,
        string place,
        CancellationToken cancellationToken)
        => Task.FromResult(NotImplemented<McpMenuResult>("get_menu"));

    private async Task RegisterAttemptCoreAsync(Guid runId, CancellationToken cancellationToken)
    {
        var updated = await dbContext.AgentRuns
            .Where(run => run.RunId == runId && run.ToolCallCount < 12)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(
                    run => run.ToolCallCount,
                    run => run.ToolCallCount + 1),
                cancellationToken);
        if (updated == 1)
            return;

        var runExists = await dbContext.AgentRuns
            .AsNoTracking()
            .AnyAsync(run => run.RunId == runId, cancellationToken);
        if (!runExists)
            throw new McpToolError(404, "run-not-found", "The planning run is unavailable.");

        throw new McpToolError(
            429,
            "tool-call-limit-reached",
            "This attempt would exceed the run tool-call limit.");
    }

    public Task<Result<McpTravelResult>> GetTravelTimeAsync(
        Guid runId,
        McpTravelRequest request,
        CancellationToken cancellationToken)
        => CaptureResultAsync(() => GetTravelTimeCoreAsync(runId, request, cancellationToken));

    private async Task<McpTravelResult> GetTravelTimeCoreAsync(
        Guid runId,
        McpTravelRequest request,
        CancellationToken cancellationToken)
    {
        await LoadRunAsync(runId, cancellationToken);
        var matrix = await LoadMatrixAsync(cancellationToken);
        var durations = new List<McpTravelDuration>(request.FromPlaceIds.Count);

        for (var index = 0; index < request.FromPlaceIds.Count; index++)
        {
            var fromPlaceId = request.FromPlaceIds[index];
            var toPlaceId = request.ToPlaceIds[index];
            if (!matrix.PlaceIndexes.TryGetValue(fromPlaceId, out var fromIndex)
                || !matrix.PlaceIndexes.TryGetValue(toPlaceId, out var toIndex))
            {
                throw new McpToolError(
                    422,
                    "tool-data-not-found",
                    "A required travel matrix place or pair is missing.");
            }

            var duration = matrix.Minutes[fromIndex][toIndex];
            if (duration is null)
            {
                throw new McpToolError(
                    422,
                    "tool-data-not-found",
                    "A required travel matrix pair is missing.");
            }

            durations.Add(new McpTravelDuration(fromPlaceId, toPlaceId, duration.Value));
        }

        return new McpTravelResult(durations);
    }

    public Task<Result<McpWeatherResult>> GetWeatherAsync(
        Guid runId,
        McpWeatherRequest request,
        CancellationToken cancellationToken)
        => CaptureResultAsync(() => GetWeatherCoreAsync(runId, request, cancellationToken));

    private async Task<McpWeatherResult> GetWeatherCoreAsync(
        Guid runId,
        McpWeatherRequest request,
        CancellationToken cancellationToken)
    {
        await LoadRunAsync(runId, cancellationToken);
        if (!DateOnly.TryParseExact(request.StartDate, "yyyy-MM-dd", out var start)
            || !DateOnly.TryParseExact(request.EndDate, "yyyy-MM-dd", out var end)
            || end < start
            || end.DayNumber - start.DayNumber + 1 is < 1 or > 7)
        {
            throw new McpToolError(400, "invalid-tool-request", "The weather date range is invalid.");
        }

        var source = await LoadWeatherAsync(cancellationToken);
        var days = new List<McpWeatherDay>();
        var holidays = new List<McpPublicHoliday>();

        for (var date = start; date <= end; date = date.AddDays(1))
        {
            var dateKey = date.ToString("yyyy-MM-dd");
            if (!source.Days.TryGetValue(dateKey, out var rain) || rain.Count != 24)
            {
                throw new McpToolError(
                    503,
                    "tool-data-unavailable",
                    "A required weather day is unavailable.");
            }

            if (rain.Any(probability => probability is < 0 or > 100))
            {
                throw new McpToolError(
                    503,
                    "tool-data-unavailable",
                    "The weather source returned invalid rain probabilities.");
            }

            days.Add(new McpWeatherDay(dateKey, rain));
        }

        foreach (var (date, name) in source.Holidays)
        {
            if (DateOnly.TryParseExact(date, "yyyy-MM-dd", out var holidayDate)
                && holidayDate >= start
                && holidayDate <= end)
            {
                holidays.Add(new McpPublicHoliday(date, name));
            }
        }

        return new McpWeatherResult(days, holidays.OrderBy(item => item.Date, StringComparer.Ordinal).ToArray());
    }

    public Task<Result<McpCostResult>> ComputeCostAsync(
        Guid runId,
        IReadOnlyList<McpScheduleDay> days,
        CancellationToken cancellationToken)
        => CaptureResultAsync(async () =>
        {
            var run = await LoadRunAsync(runId, cancellationToken);
            return await CalculateCostAsync(run, days, cancellationToken);
        });

    private async Task<McpCostResult> CalculateCostAsync(
        AgentRun run,
        IReadOnlyList<McpScheduleDay> days,
        CancellationToken cancellationToken)
    {
        var catalog = await ReadCatalogAsync(cancellationToken);
        var catalogByPlace = catalog
            .Where(place => place.PublicationState == "published" && !place.PlanningRestricted)
            .ToDictionary(place => place.SourcePlaceId, StringComparer.Ordinal);
        var catalogByItem = catalog
            .SelectMany(place => place.MenuItems.Select(item => (Place: place, Item: item)))
            .ToDictionary(entry => entry.Item.SourceItemId, entry => entry, StringComparer.Ordinal);

        var aliases = ResolveAliases(run);
        var totals = aliases.ToDictionary(alias => alias.Alias, _ => 0L, StringComparer.Ordinal);

        foreach (var day in days)
        {
            foreach (var stop in day.Stops)
            {
                if (!catalogByPlace.TryGetValue(stop.PlaceId, out var place))
                {
                    throw new McpToolError(422, "tool-data-not-found", "A selected place is missing.");
                }

                foreach (var allocation in stop.Items)
                {
                    if (allocation.Quantity is < 1 or > 99)
                    {
                        throw new McpToolError(
                            400,
                            "invalid-tool-request",
                            "Item quantity is invalid.");
                    }
                    if (!aliases.Any(alias => alias.Alias == allocation.TravelerAlias))
                    {
                        throw new McpToolError(400, "invalid-tool-request", "An unknown traveler alias was supplied.");
                    }

                    if (!catalogByItem.TryGetValue(allocation.ItemId, out var item)
                        || item.Place.SourcePlaceId != place.SourcePlaceId)
                    {
                        throw new McpToolError(422, "tool-data-not-found", "A selected item is missing or belongs to another place.");
                    }

                    try
                    {
                        totals[allocation.TravelerAlias] = checked(
                            totals[allocation.TravelerAlias]
                            + checked(item.Item.PriceVnd * allocation.Quantity));
                    }
                    catch (OverflowException)
                    {
                        throw new McpToolError(
                            422,
                            "tool-data-unavailable",
                            "The authoritative item prices exceed the supported cost range.");
                    }
                }
            }
        }

        var memberCosts = aliases
            .Select(alias => new McpMemberCost(alias.Alias, totals[alias.Alias]))
            .ToArray();
        return new McpCostResult(totals.Values.Sum(), memberCosts);
    }

    public Task<Result<McpValidationResult>> ValidatePlanAsync(
        Guid runId,
        IReadOnlyList<McpScheduleDay> days,
        CancellationToken cancellationToken)
        => CaptureResultAsync(() => ValidatePlanCoreAsync(runId, days, cancellationToken));

    private async Task<McpValidationResult> ValidatePlanCoreAsync(
        Guid runId,
        IReadOnlyList<McpScheduleDay> days,
        CancellationToken cancellationToken)
    {
        var run = await LoadRunAsync(runId, cancellationToken);
        var violations = new List<McpViolation>();
        var catalog = await ReadCatalogAsync(cancellationToken);
        var catalogByPlace = catalog.ToDictionary(place => place.SourcePlaceId, StringComparer.Ordinal);
        var catalogByItem = catalog
            .SelectMany(place => place.MenuItems.Select(item => (Place: place, Item: item)))
            .ToDictionary(entry => entry.Item.SourceItemId, entry => entry, StringComparer.Ordinal);

        foreach (var day in days)
        {
            foreach (var stop in day.Stops)
            {
                if (!catalogByPlace.TryGetValue(stop.PlaceId, out var place)
                    || place.PublicationState != "published"
                    || place.PlanningRestricted
                    || place.IsDeleted)
                {
                    violations.Add(new McpViolation("V1", "unknown-place", $"Place '{stop.PlaceId}' does not exist or is unavailable."));
                    continue;
                }

                foreach (var allocation in stop.Items)
                {
                    if (allocation.Quantity is < 1 or > 99)
                    {
                        violations.Add(new McpViolation("V1", "unknown-item", "A selected item quantity is invalid."));
                    }
                    if (!catalogByItem.TryGetValue(allocation.ItemId, out var entry))
                    {
                        violations.Add(new McpViolation("V1", "unknown-item", $"Item '{allocation.ItemId}' does not exist."));
                    }
                    else if (entry.Place.SourcePlaceId != stop.PlaceId)
                    {
                        violations.Add(new McpViolation("V1", "item-place-mismatch", $"Item '{allocation.ItemId}' does not belong to place '{stop.PlaceId}'."));
                    }
                }
            }
        }

        foreach (var day in days)
        {
            foreach (var stop in day.Stops)
            {
                if (!catalogByPlace.TryGetValue(stop.PlaceId, out var place))
                    continue;
                if (place.OpeningHoursState != CatalogDataState.Valid || place.OpeningHours is null)
                {
                    violations.Add(new McpViolation("V2", "opening-hours-unavailable", $"Opening hours are unavailable for place '{stop.PlaceId}'."));
                    continue;
                }
                if (!TryParseDateAndTime(day.Date, stop.StartTime, out var start)
                    || !TryParseDateAndTime(day.Date, stop.EndTime, out var end)
                    || end <= start)
                {
                    violations.Add(new McpViolation("V2", "outside-opening-hours", $"The stop at place '{stop.PlaceId}' has invalid times."));
                    continue;
                }
                if (!IsCovered(place.OpeningHours, start, end))
                {
                    violations.Add(new McpViolation("V2", "outside-opening-hours", $"The stop at place '{stop.PlaceId}' is outside opening hours."));
                }
            }
        }

        await ValidateTravelAsync(days, violations, cancellationToken);
        await ValidateCostAsync(run, days, violations, cancellationToken);
        await ValidateRainAsync(days, catalogByPlace, violations, cancellationToken);

        return new McpValidationResult(violations.Count == 0, violations);
    }

    private async Task<AgentRun> LoadRunAsync(Guid runId, CancellationToken cancellationToken)
    {
        var run = await dbContext.AgentRuns
            .AsNoTracking()
            .Include(item => item.PlanningSession)
            .ThenInclude(session => session.Members)
            .SingleOrDefaultAsync(item => item.RunId == runId, cancellationToken)
            ?? throw new McpToolError(404, "run-not-found", "The planning run is unavailable.");
        await EnsureMembershipContextAsync(run, cancellationToken);
        return run;
    }

    private async Task<IReadOnlyList<PlaceCatalogRecord>> ReadCatalogAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            return await placeCatalog.ReadAsync(cancellationToken);
        }
        catch (PlaceCatalogUnavailableException)
        {
            throw new McpToolError(
                503,
                "tool-data-unavailable",
                "The authoritative place catalog is unavailable.");
        }
    }

    private async Task EnsureMembershipContextAsync(
        AgentRun run,
        CancellationToken cancellationToken)
    {
        var planningSession = run.PlanningSession;
        var members = planningSession?.Members;
        if (planningSession is null
            || members is not { Count: > 0 }
            || members.Any(member => string.IsNullOrWhiteSpace(member.TravelerAlias))
            || members.Select(member => member.TravelerAlias).Distinct(StringComparer.Ordinal).Count() != members.Count
            || !members.Any(member => member.AccountId == planningSession.OwnerAccountId))
        {
            throw new McpToolError(
                409,
                "planning-context-changed",
                "The run membership context is no longer valid.");
        }

        var expected = members
            .Select(member => member.AccountId)
            .OrderBy(accountId => accountId)
            .ToArray();
        var current = await dbContext.GroupMemberships
            .AsNoTracking()
            .Where(membership => membership.GroupId == planningSession.GroupId)
            .Select(membership => membership.AccountId)
            .OrderBy(accountId => accountId)
            .ToArrayAsync(cancellationToken);
        if (!expected.SequenceEqual(current))
        {
            throw new McpToolError(
                409,
                "planning-context-changed",
                "The run membership context is no longer valid.");
        }
    }

    private static AliasContext[] ResolveAliases(AgentRun run)
        => run.PlanningSession.Members
            .OrderBy(member => member.TravelerAlias, StringComparer.Ordinal)
            .Select(member => new AliasContext(member.TravelerAlias, member.AccountId))
            .ToArray();

    private async Task<TravelMatrix> LoadMatrixAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = File.OpenRead(
                ResolveDataPath(options.TravelTimeMatrixPath, "travel_time_matrix.json"));
            var root = await JsonSerializer.DeserializeAsync<JsonElement>(
                stream,
                cancellationToken: cancellationToken);
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("place_ids", out var placeIdsElement)
                || !root.TryGetProperty("minutes", out var minutesElement)
                || placeIdsElement.ValueKind != JsonValueKind.Array
                || minutesElement.ValueKind != JsonValueKind.Array)
            {
                throw new McpToolError(
                    503,
                    "tool-data-unavailable",
                    "The authoritative travel matrix is unavailable.");
            }

            var placeIds = placeIdsElement.EnumerateArray()
                .Select(item => item.ValueKind == JsonValueKind.String ? item.GetString() : null)
                .ToArray();
            if (placeIds.Any(string.IsNullOrWhiteSpace)
                || placeIds.Distinct(StringComparer.Ordinal).Count() != placeIds.Length)
            {
                throw new McpToolError(503, "tool-data-unavailable", "The authoritative travel matrix is unavailable.");
            }
            var indexes = placeIds
                .Select((placeId, index) => (placeId: placeId!, index))
                .ToDictionary(entry => entry.placeId, entry => entry.index, StringComparer.Ordinal);
            var minutes = new int?[placeIds.Length][];

            var rowIndex = 0;
            foreach (var rowElement in minutesElement.EnumerateArray())
            {
                if (rowIndex >= placeIds.Length || rowElement.ValueKind != JsonValueKind.Array)
                {
                    throw new McpToolError(
                        503,
                        "tool-data-unavailable",
                        "The authoritative travel matrix is unavailable.");
                }

                var row = new int?[placeIds.Length];
                var columnIndex = 0;
                foreach (var valueElement in rowElement.EnumerateArray())
                {
                    if (columnIndex >= placeIds.Length
                        || valueElement.ValueKind != JsonValueKind.Null
                            && (valueElement.ValueKind != JsonValueKind.Number
                                || !valueElement.TryGetInt32(out var value)
                                || value < 0))
                    {
                        throw new McpToolError(
                            503,
                            "tool-data-unavailable",
                            "The authoritative travel matrix is unavailable.");
                    }
                    row[columnIndex] = valueElement.ValueKind == JsonValueKind.Number
                        ? valueElement.GetInt32()
                        : null;
                    columnIndex++;
                }
                if (columnIndex != placeIds.Length)
                    throw new McpToolError(503, "tool-data-unavailable", "The authoritative travel matrix is unavailable.");

                minutes[rowIndex] = row;
                rowIndex++;
            }

            if (placeIds.Length == 0 || rowIndex != placeIds.Length)
            {
                throw new McpToolError(
                    503,
                    "tool-data-unavailable",
                    "The authoritative travel matrix is unavailable.");
            }

            return new TravelMatrix(indexes, minutes);
        }
        catch (McpToolError)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is IOException
            or UnauthorizedAccessException
            or JsonException)
        {
            throw new McpToolError(
                503,
                "tool-data-unavailable",
                "The authoritative travel matrix is unavailable.");
        }
    }

    private async Task<WeatherSource> LoadWeatherAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = File.OpenRead(
                ResolveDataPath(options.WeatherDataPath, "weather_forecast.json"));
            var root = await JsonSerializer.DeserializeAsync<JsonElement>(
                stream,
                cancellationToken: cancellationToken);
            var days = new Dictionary<string, IReadOnlyList<int>>(StringComparer.Ordinal);
            var holidays = new List<(string Date, string Name)>();

            if (root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("days", out var daysElement)
                && daysElement.ValueKind == JsonValueKind.Object)
            {
                foreach (var dayProperty in daysElement.EnumerateObject())
                {
                    if (dayProperty.Value.ValueKind != JsonValueKind.Object
                        || !dayProperty.Value.TryGetProperty("rain", out var rainElement)
                        || rainElement.ValueKind != JsonValueKind.Array)
                    {
                        continue;
                    }

                    var rain = rainElement.EnumerateArray()
                        .Select(value => value.ValueKind == JsonValueKind.Number
                            && value.TryGetInt32(out var probability)
                                ? probability
                                : -1)
                        .ToArray();
                    days[dayProperty.Name] = rain;

                    if (dayProperty.Value.TryGetProperty("holiday", out var holidayElement)
                        && holidayElement.ValueKind == JsonValueKind.String
                        && !string.IsNullOrWhiteSpace(holidayElement.GetString()))
                    {
                        holidays.Add((dayProperty.Name, holidayElement.GetString()!));
                    }
                }
            }
            else if (root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("days", out var contractDaysElement)
                && contractDaysElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var dayElement in contractDaysElement.EnumerateArray())
                {
                    if (dayElement.ValueKind != JsonValueKind.Object
                        || !dayElement.TryGetProperty("date", out var dateElement)
                        || dateElement.ValueKind != JsonValueKind.String
                        || !dayElement.TryGetProperty("rainProbabilityPercent", out var rainElement)
                        || rainElement.ValueKind != JsonValueKind.Array)
                    {
                        continue;
                    }

                    var rain = rainElement.EnumerateArray()
                        .Select(value => value.ValueKind == JsonValueKind.Number
                            && value.TryGetInt32(out var probability)
                                ? probability
                                : -1)
                        .ToArray();
                    days[dateElement.GetString()!] = rain;
                }
            }

            if (root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("publicHolidays", out var holidaysElement)
                && holidaysElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var holidayElement in holidaysElement.EnumerateArray())
                {
                    if (holidayElement.ValueKind == JsonValueKind.Object
                        && holidayElement.TryGetProperty("date", out var dateElement)
                        && dateElement.ValueKind == JsonValueKind.String
                        && holidayElement.TryGetProperty("name", out var nameElement)
                        && nameElement.ValueKind == JsonValueKind.String)
                    {
                        holidays.Add((dateElement.GetString()!, nameElement.GetString()!));
                    }
                }
            }

            return new WeatherSource(days, holidays);
        }
        catch (McpToolError)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is IOException
            or UnauthorizedAccessException
            or JsonException)
        {
            throw new McpToolError(
                503,
                "tool-data-unavailable",
                "The authoritative weather source is unavailable.");
        }
    }

    private string ResolveDataPath(string? configuredPath, string defaultFileName)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            return Path.GetFullPath(Path.IsPathRooted(configuredPath)
                ? configuredPath
                : Path.Combine(contentRootPath, configuredPath));
        }

        var publishedPath = Path.Combine(contentRootPath, "atp-data-export", defaultFileName);
        return File.Exists(publishedPath)
            ? publishedPath
            : Path.GetFullPath(Path.Combine(
                contentRootPath,
                "..",
                "..",
                "atp-data-export",
                defaultFileName));
    }

    private async Task ValidateTravelAsync(
        IReadOnlyList<McpScheduleDay> days,
        List<McpViolation> violations,
        CancellationToken cancellationToken)
    {
        TravelMatrix matrix;
        try
        {
            matrix = await LoadMatrixAsync(cancellationToken);
        }
        catch (McpToolError)
        {
            violations.Add(new McpViolation("V3", "travel-time-unavailable", "The travel-time matrix is unavailable."));
            return;
        }

        foreach (var day in days)
        {
            McpScheduleStop? previous = null;
            foreach (var stop in day.Stops)
            {
                if (previous is not null)
                {
                    if (!TryParseDateAndTime(day.Date, previous.EndTime, out var previousEnd)
                        || !TryParseDateAndTime(day.Date, stop.StartTime, out var stopStart))
                    {
                        continue;
                    }

                    if (matrix.PlaceIndexes.TryGetValue(previous.PlaceId, out var fromIndex)
                        && matrix.PlaceIndexes.TryGetValue(stop.PlaceId, out var toIndex))
                    {
                        var duration = matrix.Minutes[fromIndex][toIndex];
                        if (duration is null)
                        {
                            violations.Add(new McpViolation("V3", "travel-time-unavailable", "The required travel-time pair is unavailable."));
                        }
                        else
                        {
                            var available = (stopStart - previousEnd).TotalMinutes;
                            if (available < duration.Value)
                            {
                                violations.Add(new McpViolation("V3", "travel-gap-too-short", "Travel time exceeds the available gap."));
                            }
                        }
                    }
                    else
                    {
                        violations.Add(new McpViolation("V3", "travel-time-unavailable", "The required travel-time pair is unavailable."));
                    }
                }

                previous = stop;
            }
        }
    }

    private async Task ValidateCostAsync(
        AgentRun run,
        IReadOnlyList<McpScheduleDay> days,
        List<McpViolation> violations,
        CancellationToken cancellationToken)
    {
        if (run.PlanningSession.TotalBudgetVnd is not { } totalBudget)
        {
            violations.Add(new McpViolation("V4", "budget-not-configured", "A required budget is not configured."));
            return;
        }

        var capsByAlias = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var member in run.PlanningSession.Members)
        {
            if (member.CapVnd is not { } cap)
            {
                violations.Add(new McpViolation("V4", "budget-not-configured", "A required budget is not configured."));
                return;
            }

            capsByAlias.Add(member.TravelerAlias, cap);
        }

        var lowestCap = capsByAlias.Values.Min();
        McpCostResult cost;
        try
        {
            cost = await CalculateCostAsync(run, days, cancellationToken);
        }
        catch (McpToolError error) when (error.Code is "tool-data-not-found" or "invalid-tool-request")
        {
            violations.Add(new McpViolation("V4", "cost-unavailable", "Cost could not be calculated for the supplied schedule."));
            return;
        }

        if (cost.GroupTotalVnd > totalBudget)
            violations.Add(new McpViolation("V4", "group-total-exceeded", "The schedule exceeds the planning-session total."));
        foreach (var member in cost.Members)
        {
            if (!capsByAlias.TryGetValue(member.TravelerAlias, out var memberCap))
            {
                violations.Add(new McpViolation("V4", "cost-unavailable", "Cost could not be calculated for the supplied schedule."));
                return;
            }
            if (member.TotalVnd > memberCap)
                violations.Add(new McpViolation("V4", "member-budget-exceeded", $"The schedule exceeds traveler '{member.TravelerAlias}' budget."));
            if (member.TotalVnd > lowestCap)
                violations.Add(new McpViolation("V4", "lowest-group-cap-exceeded", $"The schedule exceeds the lowest planning-member cap for traveler '{member.TravelerAlias}'."));
        }
    }

    private async Task ValidateRainAsync(
        IReadOnlyList<McpScheduleDay> days,
        Dictionary<string, PlaceCatalogRecord> catalogByPlace,
        List<McpViolation> violations,
        CancellationToken cancellationToken)
    {
        WeatherSource weather;
        try
        {
            weather = await LoadWeatherAsync(cancellationToken);
        }
        catch (McpToolError)
        {
            violations.Add(new McpViolation("V5", "weather-unavailable", "The weather source is unavailable."));
            return;
        }

        foreach (var day in days)
        {
            if (!weather.Days.TryGetValue(day.Date, out var rain)
                || rain.Count != 24
                || rain.Any(probability => probability is < 0 or > 100))
            {
                foreach (var stop in day.Stops)
                {
                    if (catalogByPlace.TryGetValue(stop.PlaceId, out var place)
                        && place.IndoorOutdoor == "outdoor")
                    {
                        violations.Add(new McpViolation("V5", "weather-unavailable", $"Weather coverage is unavailable for place '{stop.PlaceId}'."));
                    }
                }
                continue;
            }

            foreach (var stop in day.Stops)
            {
                if (!catalogByPlace.TryGetValue(stop.PlaceId, out var place)
                    || place.IndoorOutdoor != "outdoor"
                    || !TryParseDateAndTime(day.Date, stop.StartTime, out var start)
                    || !TryParseDateAndTime(day.Date, stop.EndTime, out var end))
                {
                    continue;
                }

                var firstHour = start.Hour;
                var lastHour = end.Minute == 0
                    ? end.Hour - 1
                    : end.Hour;
                for (var hour = firstHour; hour <= lastHour && hour is >= 0 and < 24; hour++)
                {
                    if (rain[hour] > OutdoorRainRiskThresholdPercent)
                    {
                        violations.Add(new McpViolation(
                            "V5",
                            "rain-risk-too-high",
                            $"Outdoor stop '{stop.PlaceId}' has rain risk above {OutdoorRainRiskThresholdPercent} percent."));
                        break;
                    }
                }
            }
        }
    }

    private static bool TryParseDateAndTime(
        string date,
        string time,
        out DateTimeOffset value)
    {
        value = default;
        if (!DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateValue)
            || !TimeSpan.TryParseExact(time, @"hh\:mm", CultureInfo.InvariantCulture, out var timeValue))
        {
            return false;
        }

        var local = new DateTime(
            dateValue.Year,
            dateValue.Month,
            dateValue.Day,
            timeValue.Hours,
            timeValue.Minutes,
            0,
            DateTimeKind.Unspecified);
        value = new DateTimeOffset(local, TimeSpan.FromHours(7));
        return true;
    }

    private static bool IsCovered(
        WeeklyOpeningHours hours,
        DateTimeOffset start,
        DateTimeOffset end)
    {
        var current = start;
        var coveredSegments = new List<(long Start, long End)>();
        for (var date = start.Date.AddDays(-1); date <= end.Date; date = date.AddDays(1))
        {
            var day = date.DayOfWeek;
            if (!hours.Days.TryGetValue(day, out var periods))
                continue;

            var dayStart = new DateTimeOffset(
                date.Year,
                date.Month,
                date.Day,
                0,
                0,
                0,
                TimeSpan.FromHours(7));
            foreach (var period in periods)
            {
                var periodStart = dayStart.AddMinutes(period.OpensAtMinutes);
                var periodEnd = dayStart.AddMinutes(period.ClosesAtMinutes);
                coveredSegments.Add((
                    periodStart.Ticks,
                    periodEnd.Ticks));
            }
        }

        if (coveredSegments.Count == 0)
            return false;

        coveredSegments = coveredSegments
            .OrderBy(segment => segment.Start)
            .ToList();
        var coveredUntil = start.Ticks;
        foreach (var segment in coveredSegments)
        {
            if (segment.End <= coveredUntil)
                continue;
            if (segment.Start > coveredUntil)
                return false;
            if (segment.End > coveredUntil)
                coveredUntil = segment.End;
            if (coveredUntil >= end.Ticks)
                return true;
        }
        return coveredUntil >= end.Ticks;
    }

    private static async Task<Result<T>> CaptureResultAsync<T>(Func<Task<T>> operation)
    {
        try
        {
            return Result.Success(await operation());
        }
        catch (McpToolError error)
        {
            return Result.Failure<T>(ToDomainError(error));
        }
    }

    private static Error ToDomainError(McpToolError error)
        => new(
            $"https://ai-travel.example/problems/{error.Code}",
            error.Detail,
            error.Code);

    private static Result<T> NotImplemented<T>(string toolName)
        => Result.Failure<T>(new Error(
            "https://ai-travel.example/problems/tool-not-implemented",
            $"The {toolName} tool is not implemented.",
            "tool-not-implemented"));

    private sealed record AliasContext(string Alias, Guid AccountId);
    private sealed record TravelMatrix(
        IReadOnlyDictionary<string, int> PlaceIndexes,
        int?[][] Minutes);
    private sealed record WeatherSource(
        IReadOnlyDictionary<string, IReadOnlyList<int>> Days,
        IReadOnlyList<(string Date, string Name)> Holidays);
    private sealed class McpToolError(int statusCode, string code, string detail) : Exception(detail)
    {
        public int StatusCode { get; } = statusCode;
        public string Code { get; } = code;
        public string Detail { get; } = detail;
    }
}
