using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AITravelPlanner.WebApi.Abstractions;
using AITravelPlanner.Application.Mcp;
using AITravelPlanner.Application.Graph1;
using AITravelPlanner.Infrastructure.Observability;
using Domain.Shared;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using MediatR;

namespace AITravelPlanner.WebApi.Controllers;

[Route("mcp/tools")]
public sealed class McpToolsController(
    ISender sender,
    IMcpToolService toolService,
    IGraph1McpGuard guard,
    IConfiguration configuration) : ApiController(sender)
{
    private const string SecretHeader = "X-MCP-Secret-Key";

    [HttpPost]
    [RequestSizeLimit(262144)]
    public async Task<IActionResult> Invoke(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";

        var workerSecret = configuration["Graph1:WorkerSecret"];
        var mcpSecret = configuration["MCP:SecretKey"];
        if (!Request.IsHttps || string.IsNullOrWhiteSpace(workerSecret)
            || (!string.IsNullOrWhiteSpace(mcpSecret) && FixedTimeEquals(workerSecret, mcpSecret))
            || !Request.Headers.TryGetValue(SecretHeader, out var secretHeader)
            || secretHeader.Count != 1
            || !FixedTimeEquals(secretHeader[0] ?? string.Empty, workerSecret)
            || !Request.Headers.TryGetValue("X-Run-Capability", out var capability)
            || capability.Count != 1 || string.IsNullOrWhiteSpace(capability[0])
            || !Request.Headers.TryGetValue("X-Lease-Id", out var leaseHeader)
            || leaseHeader.Count != 1 || !Guid.TryParseExact(leaseHeader[0], "D", out var leaseId)
            || !Request.Headers.TryGetValue("X-Fencing-Token", out var fenceHeader)
            || fenceHeader.Count != 1
            || !long.TryParse(fenceHeader[0], NumberStyles.None, CultureInfo.InvariantCulture, out var fence)
            || fence < 1)
        {
            return HandleMcpFailure(Result.Failure(CreateError(
                "unauthenticated",
                "A valid worker credential, capability and lease are required.")));
        }

        if (!Request.HasJsonContentType())
            return InvalidToolRequest("The request content type must be application/json.");

        JsonDocument document;
        try
        {
            document = await JsonDocument.ParseAsync(
                Request.Body,
                cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            return InvalidToolRequest("The request body must be valid JSON.");
        }

        using (document)
        {
            var body = document.RootElement;
            if (body.ValueKind != JsonValueKind.Object)
                return InvalidToolRequest("The request body must be a JSON object.");
            if (!body.TryGetProperty("runId", out var runIdElement)
                || runIdElement.ValueKind != JsonValueKind.String
                || !Guid.TryParseExact(runIdElement.GetString(), "D", out var runId))
            {
                return InvalidToolRequest("A canonical runId is required.");
            }

            var workerStage = "graph1";
            if (Request.Headers.TryGetValue("X-Worker-Stage", out var stageHeader))
            {
                if (stageHeader.Count != 1 || stageHeader[0] is not ("graph1" or "graph2"))
                    return HandleMcpFailure(Result.Failure(CreateError(
                        "unauthenticated", "A valid worker stage is required.")));
                workerStage = stageHeader[0]!;
            }
            var credentials = new Graph1McpCredentials(runId, leaseId, fence, capability[0]!, workerStage);
            var attempt = await guard.ReserveAsync(credentials, cancellationToken);
            if (!attempt.IsSuccess)
                return HandleMcpFailure(attempt);

            // Only reserved, authorized attempts enter the Core tool denominator.
            var tool = body.TryGetProperty("toolName", out var name) && name.ValueKind == JsonValueKind.String
                ? AllowlistedTool(name.GetString()) : "unknown";
            using var operation = PlanningTelemetry.Start("backend.tool", runId);
            operation.Set("tool.name", tool);
            var structure = "not-evaluated";
            var outcome = "failed";
            try
            {
                var response = await InvokeReservedAsync(body, credentials, cancellationToken);
                if (response is OkObjectResult { Value: ToolResponse output })
                {
                    var valid = HasRequiredOutput(output.Result);
                    structure = valid ? "valid" : "invalid";
                    outcome = valid ? "success" : "invalid-output";
                }
                else if (response is ObjectResult { Value: ProblemDetails { Title: "invalid-tool-request" } })
                {
                    structure = "invalid";
                    outcome = "invalid-input";
                }
                return response;
            }
            finally
            {
                operation.Complete(outcome, structure);
                PlanningTelemetry.RecordTool(tool, structure, outcome);
            }
        }
    }

    private static string AllowlistedTool(string? tool)
        => tool is "get_travel_time" or "get_weather" or "compute_cost" or "validate_plan"
            or "get_profile" or "search_places" or "get_menu" ? tool : "unknown";

    private async Task<IActionResult> InvokeReservedAsync(
        JsonElement body, Graph1McpCredentials credentials, CancellationToken cancellationToken)
    {
        if (!HasOnlyProperties(body, ["runId", "toolName", "arguments"]))
            return InvalidToolRequest("The request envelope contains an unknown or duplicate property.");
        if (!body.TryGetProperty("toolName", out var toolNameElement)
            || toolNameElement.ValueKind != JsonValueKind.String)
        {
            return InvalidToolRequest("A toolName is required.");
        }
        if (!body.TryGetProperty("arguments", out var arguments)
            || arguments.ValueKind != JsonValueKind.Object)
        {
            return InvalidToolRequest("A JSON arguments object is required.");
        }

        var toolName = toolNameElement.GetString();
        var authorization = await guard.BeginOperationAsync(
            credentials, cancellationToken, lockCatalog: toolName == "get_menu");
        if (authorization.IsFailure)
            return HandleMcpFailure(authorization);
        IActionResult response;
        try
        {
            response = await DispatchToolAsync(credentials.RunId, toolName, arguments, cancellationToken);
        }
        catch
        {
            await guard.CompleteOperationAsync(false, CancellationToken.None);
            throw;
        }

        var completion = await guard.CompleteOperationAsync(response is OkObjectResult, cancellationToken);
        return completion.IsSuccess ? response : HandleMcpFailure(completion);
    }

    private async Task<IActionResult> DispatchToolAsync(
        Guid runId, string? toolName, JsonElement arguments, CancellationToken cancellationToken)
    {
        object result;
        switch (toolName)
        {
            case "get_travel_time":
                if (!TryParseTravelArguments(arguments, out var travel))
                    return InvalidToolRequest("The get_travel_time arguments are invalid.");
                var travelResult = await toolService.GetTravelTimeAsync(runId, travel!, cancellationToken);
                if (!travelResult.IsSuccess)
                    return HandleMcpFailure(travelResult);
                result = travelResult.Value;
                break;
            case "get_weather":
                if (!TryParseWeatherArguments(arguments, out var weather))
                    return InvalidToolRequest("The get_weather arguments are invalid.");
                var weatherResult = await toolService.GetWeatherAsync(runId, weather!, cancellationToken);
                if (!weatherResult.IsSuccess)
                    return HandleMcpFailure(weatherResult);
                result = weatherResult.Value;
                break;
            case "compute_cost":
                if (!TryParseScheduleArguments(arguments, out var costDays))
                    return InvalidToolRequest("The compute_cost arguments are invalid.");
                var costResult = await toolService.ComputeCostAsync(runId, costDays!, cancellationToken);
                if (!costResult.IsSuccess)
                    return HandleMcpFailure(costResult);
                result = costResult.Value;
                break;
            case "validate_plan":
                if (!TryParseScheduleArguments(arguments, out var validationDays))
                    return InvalidToolRequest("The validate_plan arguments are invalid.");
                var validationResult = await toolService.ValidatePlanAsync(runId, validationDays!, cancellationToken);
                if (!validationResult.IsSuccess)
                    return HandleMcpFailure(validationResult);
                result = validationResult.Value;
                break;
            case "get_profile":
                if (!TryParseProfileArguments(arguments, out var member))
                    return InvalidToolRequest("The get_profile arguments are invalid.");
                var profileResult = await toolService.GetProfileAsync(
                    runId,
                    member!,
                    cancellationToken);
                if (!profileResult.IsSuccess)
                    return HandleMcpFailure(profileResult);
                result = profileResult.Value;
                break;
            case "search_places":
                if (!TryParsePlaceSearchArguments(arguments, out var searchRequest))
                    return InvalidToolRequest("The search_places arguments are invalid.");
                var searchResult = await toolService.SearchPlacesAsync(
                    runId,
                    searchRequest!,
                    cancellationToken);
                if (!searchResult.IsSuccess)
                    return HandleMcpFailure(searchResult);
                result = searchResult.Value;
                break;
            case "get_menu":
                if (!TryParseMenuArguments(arguments, out var place))
                    return InvalidToolRequest("The get_menu arguments are invalid.");
                var menuResult = await toolService.GetMenuAsync(
                    runId,
                    place!,
                    cancellationToken);
                if (!menuResult.IsSuccess)
                    return HandleMcpFailure(menuResult);
                result = menuResult.Value;
                break;
            default:
                return InvalidToolRequest("Unsupported toolName.");
        }

        return Ok(new ToolResponse(toolName, result));
    }

    private sealed record ToolResponse(string? ToolName, object Result);

    // A service/data failure is not a schema failure. Only successful DTOs are
    // evaluated here, including required nested fields that nullable annotations
    // alone cannot enforce at runtime.
    private static bool HasRequiredOutput(object? result)
        => result switch
        {
            McpTravelResult value => value.Durations is not null && value.Durations.All(item =>
                item is not null && item.FromPlaceId is not null && item.ToPlaceId is not null),
            McpWeatherResult value => value.Days is not null && value.PublicHolidays is not null
                && value.Days.All(item => item is not null && item.Date is not null
                    && item.RainProbabilityPercent is not null)
                && value.PublicHolidays.All(item => item is not null && item.Date is not null && item.Name is not null),
            McpCostResult value => value.Members is not null && value.Members.All(item =>
                item is not null && item.TravelerAlias is not null),
            McpValidationResult value => value.Violations is not null && value.Violations.All(item =>
                item is not null && item.Rule is not null && item.Code is not null && item.Message is not null),
            McpProfileResult value => value.Members is not null && value.Members.All(item =>
                item is not null && item.TravelerAlias is not null && item.Interests is not null
                && item.VisitedPlaceIds is not null && item.Interests.All(text => text is not null)
                && item.VisitedPlaceIds.All(text => text is not null)),
            McpPlaceSearchResult value => value.Items is not null && value.Items.All(item =>
                item is not null && item.PlaceId is not null && item.Name is not null && item.Category is not null
                && item.CategoryLabel is not null && item.District is not null && item.Address is not null
                && item.Description is not null && item.Interests is not null
                && item.Interests.All(text => text is not null)
                && item.PlanningEligibility is { Reasons: not null } eligibility
                && eligibility.Reasons.All(text => text is not null)
                && (item.OpeningHours is null || item.OpeningHours.Values.All(periods => periods is not null
                    && periods.All(period => period is not null && period.OpensAt is not null && period.ClosesAt is not null)))),
            McpMenuResult value => value.Places is not null && value.Places.All(place =>
                place is not null && place.PlaceId is not null && place.Items is not null
                && place.Items.All(item => item is not null && item.ItemId is not null
                    && item.Name is not null && item.Kind is not null)),
            _ => false
        };

    private static bool FixedTimeEquals(string left, string right)
    {
        var leftBytes = SHA256.HashData(Encoding.UTF8.GetBytes(left));
        var rightBytes = SHA256.HashData(Encoding.UTF8.GetBytes(right));
        return CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
    }

    private ObjectResult InvalidToolRequest(string detail)
        => Problem(
            StatusCodes.Status400BadRequest,
            "https://ai-travel.example/problems/invalid-tool-request",
            "invalid-tool-request",
            detail);

    private IActionResult HandleMcpFailure(Result result)
    {
        Response.ContentType = "application/problem+json";
        var failure = HandleFailure(result, StatusCodeFor(result.Error.Code));
        if (failure is ObjectResult { Value: ProblemDetails problemDetails })
            problemDetails.Extensions["code"] = result.Error.Title;
        return failure;
    }

    private static Error CreateError(string code, string detail)
        => new($"https://ai-travel.example/problems/{code}", detail, code);

    private static int StatusCodeFor(string errorCode)
        => errorCode switch
        {
            "https://ai-travel.example/problems/unauthenticated" => StatusCodes.Status401Unauthorized,
            "https://ai-travel.example/problems/run-capability-invalid" => StatusCodes.Status403Forbidden,
            "https://ai-travel.example/problems/lease-not-current" => StatusCodes.Status409Conflict,
            "https://ai-travel.example/problems/run-not-found" => StatusCodes.Status404NotFound,
            "https://ai-travel.example/problems/planning-context-changed" => StatusCodes.Status409Conflict,
            "https://ai-travel.example/problems/proposal-not-current" => StatusCodes.Status409Conflict,
            "https://ai-travel.example/problems/candidate-proposal-not-ready" => StatusCodes.Status409Conflict,
            "https://ai-travel.example/problems/no-confirmed-selection" => StatusCodes.Status409Conflict,
            "https://ai-travel.example/problems/tool-data-not-found" => StatusCodes.Status422UnprocessableEntity,
            "https://ai-travel.example/problems/budget-not-configured" => StatusCodes.Status422UnprocessableEntity,
            "https://ai-travel.example/problems/tool-call-limit-reached" => StatusCodes.Status429TooManyRequests,
            "https://ai-travel.example/problems/tool-data-unavailable" => StatusCodes.Status503ServiceUnavailable,
            "https://ai-travel.example/problems/internal-error" => StatusCodes.Status500InternalServerError,
            "https://ai-travel.example/problems/tool-not-implemented" => StatusCodes.Status501NotImplemented,
            _ => StatusCodes.Status400BadRequest
        };

    private ObjectResult Problem(
        int status,
        string type,
        string title,
        string detail)
        => ProblemDetails(
            status,
            type,
            title,
            detail);

    private ObjectResult ProblemDetails(
        int status,
        string type,
        string title,
        string detail)
    {
        var problemDetails = new ProblemDetails
        {
            Type = type,
            Title = title,
            Status = status,
            Detail = detail,
            Instance = HttpContext.Request.Path
        };
        problemDetails.Extensions["code"] = type[(type.LastIndexOf('/') + 1)..];
        return StatusCode(status, problemDetails);
    }

    private static bool HasOnlyProperties(JsonElement element, IEnumerable<string> allowed)
    {
        if (element.ValueKind != JsonValueKind.Object)
            return false;
        var properties = element.EnumerateObject().ToArray();
        return properties.Length == properties.Select(property => property.Name).Distinct(StringComparer.Ordinal).Count()
            && properties.All(property => allowed.Contains(property.Name));
    }

    private static bool TryParseTravelArguments(
        JsonElement arguments,
        out McpTravelRequest? request)
    {
        request = null;
        if (!HasOnlyProperties(arguments, ["fromPlaceIds", "toPlaceIds"])
            || !arguments.TryGetProperty("fromPlaceIds", out var fromElement)
            || !arguments.TryGetProperty("toPlaceIds", out var toElement)
            || fromElement.ValueKind != JsonValueKind.Array
            || toElement.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var from = ReadStringArray(fromElement);
        var to = ReadStringArray(toElement);
        if (from is null || to is null || from.Count is < 1 or > 50
            || to.Count is < 1 or > 50 || from.Count != to.Count)
        {
            return false;
        }

        request = new McpTravelRequest(from, to);
        return true;
    }

    private static bool TryParseProfileArguments(
        JsonElement arguments,
        out string? member)
    {
        member = null;
        if (!HasOnlyProperties(arguments, ["member"])
            || !arguments.TryGetProperty("member", out var memberElement)
            || memberElement.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(memberElement.GetString()))
        {
            return false;
        }

        member = memberElement.GetString();
        return true;
    }

    private static bool TryParsePlaceSearchArguments(
        JsonElement arguments,
        out McpPlaceSearchRequest? request)
    {
        request = null;
        if (arguments.ValueKind != JsonValueKind.Object)
            return false;

        var allowed = new HashSet<string>(
            ["type", "district", "setting", "priceLevel", "date", "time"],
            StringComparer.Ordinal);
        var properties = arguments.EnumerateObject().ToArray();
        if (properties.Length != properties.Select(property => property.Name)
                .Distinct(StringComparer.Ordinal).Count()
            || properties.Any(property => !allowed.Contains(property.Name)))
        {
            return false;
        }

        if (!TryReadOptionalString(arguments, "type", out var type)
            || !TryReadOptionalString(arguments, "district", out var district)
            || !TryReadOptionalString(arguments, "setting", out var setting)
            || !TryReadOptionalString(arguments, "date", out var date)
            || !TryReadOptionalString(arguments, "time", out var time))
        {
            return false;
        }

        int? priceLevel = null;
        if (arguments.TryGetProperty("priceLevel", out var priceElement))
        {
            if (priceElement.ValueKind != JsonValueKind.Number
                || !priceElement.TryGetInt32(out var parsedPriceLevel)
                || parsedPriceLevel is < 1 or > 4)
            {
                return false;
            }

            priceLevel = parsedPriceLevel;
        }

        if (setting is not null && setting is not ("indoor" or "outdoor"))
            return false;

        if (date is not null
            && !DateOnly.TryParseExact(
                date,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out _))
        {
            return false;
        }

        if (time is not null
            && time != "24:00"
            && !TimeOnly.TryParseExact(
                time,
                "HH:mm",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out _))
        {
            return false;
        }

        if (time is not null && date is null)
            return false;

        request = new McpPlaceSearchRequest(type, district, setting, priceLevel, date, time);
        return true;
    }

    private static bool TryParseMenuArguments(
        JsonElement arguments,
        out string? place)
    {
        place = null;
        if (!HasOnlyProperties(arguments, ["place"])
            || !arguments.TryGetProperty("place", out var placeElement)
            || placeElement.ValueKind != JsonValueKind.String
            || placeElement.GetString() != "candidate-shortlist")
        {
            return false;
        }

        place = placeElement.GetString();
        return true;
    }

    private static bool TryReadOptionalString(
        JsonElement arguments,
        string propertyName,
        out string? value)
    {
        value = null;
        if (!arguments.TryGetProperty(propertyName, out var element))
            return true;
        if (element.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(element.GetString()))
            return false;

        value = element.GetString();
        return true;
    }

    private static bool TryParseWeatherArguments(
        JsonElement arguments,
        out McpWeatherRequest? request)
    {
        request = null;
        if (!HasOnlyProperties(arguments, ["startDate", "endDate"])
            || !arguments.TryGetProperty("startDate", out var startElement)
            || !arguments.TryGetProperty("endDate", out var endElement)
            || startElement.ValueKind != JsonValueKind.String
            || endElement.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        var start = startElement.GetString();
        var end = endElement.GetString();
        if (string.IsNullOrWhiteSpace(start) || string.IsNullOrWhiteSpace(end))
            return false;
        request = new McpWeatherRequest(start, end);
        return true;
    }

    private static bool TryParseScheduleArguments(
        JsonElement arguments,
        out IReadOnlyList<McpScheduleDay>? days)
    {
        days = null;
        if (!HasOnlyProperties(arguments, ["days"])
            || !arguments.TryGetProperty("days", out var daysElement)
            || daysElement.ValueKind != JsonValueKind.Array
            || daysElement.GetArrayLength() is < 1 or > 7)
        {
            return false;
        }

        var result = new List<McpScheduleDay>();
        DateOnly? previousDate = null;
        foreach (var dayElement in daysElement.EnumerateArray())
        {
            if (!HasOnlyProperties(dayElement, ["date", "stops"])
                || !dayElement.TryGetProperty("date", out var dateElement)
                || dateElement.ValueKind != JsonValueKind.String
                || !DateOnly.TryParseExact(
                    dateElement.GetString(),
                    "yyyy-MM-dd",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var date)
                || !dayElement.TryGetProperty("stops", out var stopsElement)
                || stopsElement.ValueKind != JsonValueKind.Array
                || stopsElement.GetArrayLength() is < 1 or > 12)
            {
                return false;
            }
            if (previousDate is not null && date.DayNumber != previousDate.Value.DayNumber + 1)
                return false;

            var stops = new List<McpScheduleStop>();
            TimeSpan? previousEnd = null;
            foreach (var stopElement in stopsElement.EnumerateArray())
            {
                if (!HasOnlyProperties(stopElement, ["placeId", "startTime", "endTime", "items"])
                    || !stopElement.TryGetProperty("placeId", out var placeElement)
                    || placeElement.ValueKind != JsonValueKind.String
                    || !stopElement.TryGetProperty("startTime", out var startElement)
                    || startElement.ValueKind != JsonValueKind.String
                    || !stopElement.TryGetProperty("endTime", out var endElement)
                    || endElement.ValueKind != JsonValueKind.String
                    || !stopElement.TryGetProperty("items", out var itemsElement)
                    || itemsElement.ValueKind != JsonValueKind.Array
                    || itemsElement.GetArrayLength() is < 1 or > 50)
                {
                    return false;
                }

                var startText = startElement.GetString();
                var endText = endElement.GetString();
                if (!TimeOnly.TryParseExact(
                        startText,
                        "HH:mm",
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.None,
                        out var startTime)
                    || !TimeOnly.TryParseExact(
                        endText,
                        "HH:mm",
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.None,
                        out var endTime)
                    || endTime <= startTime
                    || previousEnd is not null && startTime.ToTimeSpan() < previousEnd.Value)
                {
                    return false;
                }

                var items = new List<McpScheduleItem>();
                var allocations = new HashSet<(string Alias, string ItemId)>();
                foreach (var itemElement in itemsElement.EnumerateArray())
                {
                    if (!HasOnlyProperties(itemElement, ["travelerAlias", "itemId", "quantity"])
                        || !itemElement.TryGetProperty("travelerAlias", out var aliasElement)
                        || aliasElement.ValueKind != JsonValueKind.String
                        || !itemElement.TryGetProperty("itemId", out var itemIdElement)
                        || itemIdElement.ValueKind != JsonValueKind.String
                        || string.IsNullOrWhiteSpace(aliasElement.GetString())
                        || string.IsNullOrWhiteSpace(itemIdElement.GetString())
                        || !itemElement.TryGetProperty("quantity", out var quantityElement)
                        || quantityElement.ValueKind != JsonValueKind.Number
                        || !quantityElement.TryGetInt32(out var quantity)
                        || quantity is < 1 or > 99)
                    {
                        return false;
                    }

                    if (!allocations.Add((aliasElement.GetString()!, itemIdElement.GetString()!)))
                        return false;

                    items.Add(new McpScheduleItem(
                        aliasElement.GetString()!,
                        itemIdElement.GetString()!,
                        quantity));
                }

                stops.Add(new McpScheduleStop(
                    placeElement.GetString()!,
                    startElement.GetString()!,
                    endElement.GetString()!,
                    items));
                previousEnd = endTime.ToTimeSpan();
            }

            result.Add(new McpScheduleDay(dateElement.GetString()!, stops));
            previousDate = date;
        }

        days = result;
        return true;
    }

    private static List<string>? ReadStringArray(JsonElement element)
    {
        var result = new List<string>();
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(item.GetString()))
            {
                return null;
            }
            result.Add(item.GetString()!);
        }
        return result;
    }
}
