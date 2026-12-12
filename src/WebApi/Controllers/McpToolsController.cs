using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AITravelPlanner.WebApi.Abstractions;
using AITravelPlanner.Application.Mcp;
using Domain.Shared;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using MediatR;

namespace AITravelPlanner.WebApi.Controllers;

[Route("mcp/tools")]
public sealed class McpToolsController(
    ISender sender,
    IMcpToolService toolService,
    IOptions<McpToolOptions> options) : ApiController(sender)
{
    private const string SecretHeader = "X-MCP-Secret-Key";

    [HttpPost]
    [RequestSizeLimit(262144)]
    public async Task<IActionResult> Invoke(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";

        if (!Request.Headers.TryGetValue(SecretHeader, out var secretHeader)
            || secretHeader.Count != 1
            || string.IsNullOrWhiteSpace(options.Value.SecretKey)
            || !FixedTimeEquals(secretHeader[0] ?? string.Empty, options.Value.SecretKey))
        {
            return HandleMcpFailure(Result.Failure(CreateError(
                "unauthenticated",
                "A valid MCP server secret is required.")));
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

            var attempt = await toolService.RegisterAttemptAsync(runId, cancellationToken);
            if (!attempt.IsSuccess)
                return HandleMcpFailure(attempt);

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
            try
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
                    case "search_places":
                    case "get_menu":
                        return Problem(
                            StatusCodes.Status501NotImplemented,
                            "https://ai-travel.example/problems/not-implemented",
                            "tool-not-implemented",
                            $"The {toolName} tool is implemented by a separate team member.");
                    default:
                        return InvalidToolRequest("Unsupported toolName.");
                }

                return Ok(new { toolName, result });
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
        }
    }

    private static bool FixedTimeEquals(string left, string right)
    {
        var leftBytes = Encoding.UTF8.GetBytes(left);
        var rightBytes = Encoding.UTF8.GetBytes(right);
        return leftBytes.Length == rightBytes.Length
            && CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
    }

    private IActionResult InvalidToolRequest(string detail)
        => Problem(
            StatusCodes.Status400BadRequest,
            "https://ai-travel.example/problems/invalid-tool-request",
            "invalid-tool-request",
            detail);

    private IActionResult HandleMcpFailure(Result result)
    {
        Response.ContentType = "application/problem+json";
        return HandleFailure(result, StatusCodeFor(result.Error.Code));
    }

    private static Error CreateError(string code, string detail)
        => new($"https://ai-travel.example/problems/{code}", detail, code);

    private static int StatusCodeFor(string errorCode)
        => errorCode switch
        {
            "https://ai-travel.example/problems/unauthenticated" => StatusCodes.Status401Unauthorized,
            "https://ai-travel.example/problems/run-not-found" => StatusCodes.Status404NotFound,
            "https://ai-travel.example/problems/planning-context-changed" => StatusCodes.Status409Conflict,
            "https://ai-travel.example/problems/tool-data-not-found" => StatusCodes.Status422UnprocessableEntity,
            "https://ai-travel.example/problems/budget-not-configured" => StatusCodes.Status422UnprocessableEntity,
            "https://ai-travel.example/problems/tool-call-limit-reached" => StatusCodes.Status429TooManyRequests,
            "https://ai-travel.example/problems/tool-data-unavailable" => StatusCodes.Status503ServiceUnavailable,
            "https://ai-travel.example/problems/internal-error" => StatusCodes.Status500InternalServerError,
            _ => StatusCodes.Status400BadRequest
        };

    private IActionResult Problem(
        int status,
        string type,
        string title,
        string detail)
        => ProblemDetails(
            status,
            type,
            title,
            detail);

    private IActionResult ProblemDetails(
        int status,
        string type,
        string title,
        string detail)
        => StatusCode(status, new ProblemDetails
        {
            Type = type,
            Title = title,
            Status = status,
            Detail = detail,
            Instance = HttpContext.Request.Path
        });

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

    private static IReadOnlyList<string>? ReadStringArray(JsonElement element)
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
