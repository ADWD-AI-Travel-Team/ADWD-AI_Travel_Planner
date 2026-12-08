using System.Globalization;
using AITravelPlanner.Application.Places;

namespace AITravelPlanner.WebApi.Places;

public static class PlacesQueryParser
{
    private static readonly HashSet<string> Categories = new(StringComparer.Ordinal)
    {
        "museum", "landmark", "religious_site", "park_nature", "entertainment",
        "art_culture", "shopping_mall", "market", "street_food", "restaurant",
        "cafe", "nightlife"
    };

    private static readonly HashSet<string> Districts = new(StringComparer.Ordinal)
    {
        "Bình Tân", "Bình Thạnh", "Cần Giờ", "Củ Chi", "Gò Vấp", "Phú Nhuận",
        "Quận 1", "Quận 10", "Quận 11", "Quận 3", "Quận 4", "Quận 5", "Quận 6",
        "Quận 7", "Quận 8", "Tân Bình", "Tân Phú", "Thủ Đức",
        "Thủ Đức (Quận 2)", "Thủ Đức (Quận 9)"
    };

    private static readonly HashSet<string> KnownKeys = new(StringComparer.Ordinal)
    {
        "page", "pageSize", "category", "district", "priceLevel",
        "planningEligible", "visitStart", "visitEnd"
    };

    public static (PlacesQuery Query, Dictionary<string, string[]> Errors) Parse(
        IQueryCollection parameters)
    {
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var unknownPresent = false;

        foreach (var (key, occurrences) in parameters)
        {
            if (!KnownKeys.Contains(key))
            {
                unknownPresent = true;
                continue;
            }

            if (occurrences.Count != 1)
            {
                AddError(errors, key, "Query parameter must occur once.");
                continue;
            }

            var value = occurrences[0];
            if (string.IsNullOrEmpty(value))
            {
                AddError(errors, key, "Value must not be empty.");
                continue;
            }

            values.Add(key, value);
        }

        if (unknownPresent)
        {
            AddError(errors, "query", "Unknown query parameter.");
        }

        var page = ParseInteger(values, errors, "page", 1, 100000, 1) ?? 1;
        var pageSize = ParseInteger(values, errors, "pageSize", 1, 50, 10) ?? 10;
        var category = ParseEnum(values, errors, "category", Categories);
        var district = ParseEnum(values, errors, "district", Districts);
        var priceLevel = ParseInteger(values, errors, "priceLevel", 1, 4, null);
        var planningEligible = false;
        if (values.TryGetValue("planningEligible", out var eligibilityValue))
        {
            if (eligibilityValue != "true")
            {
                AddError(errors, "planningEligible", "Value must be exactly true.");
            }
            else
            {
                planningEligible = true;
            }
        }

        var visitStart = ParseVisitTime(values, errors, "visitStart");
        var visitEnd = ParseVisitTime(values, errors, "visitEnd");
        var hasStart = values.ContainsKey("visitStart");
        var hasEnd = values.ContainsKey("visitEnd");
        if (hasStart != hasEnd)
        {
            AddError(errors, hasStart ? "visitEnd" : "visitStart",
                "visitStart and visitEnd must be supplied together.");
        }
        else if (visitStart is not null && visitEnd is not null && visitEnd <= visitStart)
        {
            AddError(errors, "visitStart", "visitStart must be earlier than visitEnd.");
            AddError(errors, "visitEnd", "visitEnd must be later than visitStart.");
        }

        return (
            new PlacesQuery(page, pageSize, category, district, priceLevel,
                planningEligible, visitStart, visitEnd),
            errors.ToDictionary(
                error => error.Key,
                error => error.Value.ToArray(),
                StringComparer.Ordinal));
    }

    private static int? ParseInteger(
        Dictionary<string, string> values,
        IDictionary<string, List<string>> errors,
        string key,
        int minimum,
        int maximum,
        int? defaultValue)
    {
        if (!values.TryGetValue(key, out var value))
        {
            return defaultValue;
        }

        if (!TryAsciiInteger(value, minimum, maximum, out var number))
        {
            AddError(errors, key, $"Value must be an integer from {minimum} to {maximum}.");
            return defaultValue;
        }

        return number;
    }

    private static string? ParseEnum(
        Dictionary<string, string> values,
        IDictionary<string, List<string>> errors,
        string key,
        HashSet<string> acceptedValues)
    {
        if (!values.TryGetValue(key, out var value))
        {
            return null;
        }

        if (!acceptedValues.Contains(value))
        {
            AddError(errors, key, "Value is not a supported option.");
            return null;
        }

        return value;
    }

    private static DateTimeOffset? ParseVisitTime(
        Dictionary<string, string> values,
        IDictionary<string, List<string>> errors,
        string key)
    {
        if (!values.TryGetValue(key, out var value))
        {
            return null;
        }

        if (value.Length != 22
            || value[^6..] != "+07:00"
            || !DateTimeOffset.TryParseExact(
                value,
                "yyyy-MM-dd'T'HH:mmzzz",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsed))
        {
            AddError(errors, key, "Value must be a valid HCMC date and time with offset +07:00.");
            return null;
        }

        return parsed;
    }

    private static bool TryAsciiInteger(string value, int minimum, int maximum, out int number)
    {
        number = 0;
        if (value.Length == 0)
        {
            return false;
        }

        foreach (var character in value)
        {
            if (character is < '0' or > '9')
            {
                return false;
            }

            var digit = character - '0';
            if (number > (maximum - digit) / 10)
            {
                return false;
            }

            number = number * 10 + digit;
            if (number > maximum)
            {
                return false;
            }
        }

        return number >= minimum;
    }

    private static void AddError(
        IDictionary<string, List<string>> errors,
        string key,
        string message)
    {
        if (!errors.TryGetValue(key, out var messages))
        {
            messages = [];
            errors.Add(key, messages);
        }

        messages.Add(message);
    }
}
