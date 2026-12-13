using System.Globalization;
using System.Text.Json;
using Domain.Shared;

namespace AITravelPlanner.Application.Graph1;

public static class Graph1CreateRequestValidator
{
    private static readonly Error InvalidJson = new(
        "https://ai-travel.example/problems/invalid-json",
        "The request body must be valid JSON.",
        "Invalid JSON");
    private static readonly Error InvalidRequest = new(
        "https://ai-travel.example/problems/invalid-agent-request",
        "The run request or idempotency key is invalid.",
        "Invalid request");

    public static Result<Graph1CreateRequest> Validate(string? json, string? idempotencyKey)
    {
        if (json is null)
            return Result.Failure<Graph1CreateRequest>(InvalidJson);

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return Result.Failure<Graph1CreateRequest>(InvalidJson);
        }

        using (document)
        {
            if (HasDuplicateProperties(document.RootElement))
                return Result.Failure<Graph1CreateRequest>(InvalidJson);

            if (!Guid.TryParseExact(idempotencyKey, "D", out var key)
                || !string.Equals(idempotencyKey, key.ToString("D"), StringComparison.Ordinal))
            {
                return Result.Failure<Graph1CreateRequest>(InvalidRequest);
            }

            var root = document.RootElement;
            if (!HasExactlyProperties(root, ["dates", "dailyWindow", "startingPlaceId"])
                || !root.TryGetProperty("dates", out var datesElement)
                || datesElement.ValueKind != JsonValueKind.Array
                || datesElement.GetArrayLength() is < 1 or > 7
                || !root.TryGetProperty("dailyWindow", out var window)
                || !HasExactlyProperties(window, ["startTime", "endTime"])
                || !TryReadTime(window, "startTime", out var start)
                || !TryReadTime(window, "endTime", out var end)
                || end <= start
                || !root.TryGetProperty("startingPlaceId", out var place)
                || place.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(place.GetString()))
            {
                return Result.Failure<Graph1CreateRequest>(InvalidRequest);
            }

            var dates = new List<DateOnly>(datesElement.GetArrayLength());
            foreach (var date in datesElement.EnumerateArray())
            {
                if (date.ValueKind != JsonValueKind.String
                    || !DateOnly.TryParseExact(
                        date.GetString(),
                        "yyyy-MM-dd",
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.None,
                        out var parsed)
                    || (dates.Count > 0 && parsed.DayNumber - dates[^1].DayNumber != 1))
                {
                    return Result.Failure<Graph1CreateRequest>(InvalidRequest);
                }

                dates.Add(parsed);
            }

            return Result.Success(new Graph1CreateRequest(
                key,
                dates.AsReadOnly(),
                start,
                end,
                place.GetString()!));
        }
    }

    private static bool HasExactlyProperties(JsonElement element, string[] expected)
    {
        if (element.ValueKind != JsonValueKind.Object)
            return false;

        var properties = element.EnumerateObject().Select(property => property.Name).ToArray();
        return properties.Length == expected.Length
            && properties.Distinct(StringComparer.Ordinal).Count() == expected.Length
            && expected.All(property => properties.Contains(property, StringComparer.Ordinal));
    }

    private static bool HasDuplicateProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name) || HasDuplicateProperties(property.Value))
                    return true;
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            return element.EnumerateArray().Any(HasDuplicateProperties);
        }

        return false;
    }

    private static bool TryReadTime(JsonElement element, string property, out TimeOnly time)
    {
        time = default;
        return element.TryGetProperty(property, out var value)
            && value.ValueKind == JsonValueKind.String
            && TimeOnly.TryParseExact(
                value.GetString(),
                "HH:mm",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out time);
    }
}
