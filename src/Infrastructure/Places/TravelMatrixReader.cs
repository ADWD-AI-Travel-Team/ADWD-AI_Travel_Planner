using System.Text.Json;
using AITravelPlanner.Application.Mcp;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Options;

namespace AITravelPlanner.Infrastructure.Places;

public sealed record TravelMatrix(
    IReadOnlyDictionary<string, int> PlaceIndexes,
    int?[][] Minutes);

public sealed class TravelMatrixUnavailableException(string message, Exception? innerException = null)
    : Exception(message, innerException);

public sealed class TravelMatrixReader(
    IOptions<McpToolOptions> options,
    IWebHostEnvironment environment)
{
    public async Task<TravelMatrix> ReadAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = File.OpenRead(ResolvePath());
            var root = await JsonSerializer.DeserializeAsync<JsonElement>(
                stream,
                cancellationToken: cancellationToken);
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("place_ids", out var placeIdsElement)
                || !root.TryGetProperty("minutes", out var minutesElement)
                || placeIdsElement.ValueKind != JsonValueKind.Array
                || minutesElement.ValueKind != JsonValueKind.Array)
            {
                throw new TravelMatrixUnavailableException("The authoritative travel matrix is invalid.");
            }

            var placeIds = placeIdsElement.EnumerateArray()
                .Select(item => item.ValueKind == JsonValueKind.String ? item.GetString() : null)
                .ToArray();
            if (placeIds.Length == 0
                || placeIds.Any(string.IsNullOrWhiteSpace)
                || placeIds.Distinct(StringComparer.Ordinal).Count() != placeIds.Length)
            {
                throw new TravelMatrixUnavailableException("The authoritative travel matrix is invalid.");
            }

            var indexes = placeIds
                .Select((placeId, index) => (placeId: placeId!, index))
                .ToDictionary(entry => entry.placeId, entry => entry.index, StringComparer.Ordinal);
            var minutes = new int?[placeIds.Length][];
            var rowIndex = 0;
            foreach (var rowElement in minutesElement.EnumerateArray())
            {
                if (rowIndex >= placeIds.Length || rowElement.ValueKind != JsonValueKind.Array)
                    throw new TravelMatrixUnavailableException("The authoritative travel matrix is invalid.");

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
                        throw new TravelMatrixUnavailableException("The authoritative travel matrix is invalid.");
                    }

                    row[columnIndex] = valueElement.ValueKind == JsonValueKind.Number
                        ? valueElement.GetInt32()
                        : null;
                    columnIndex++;
                }

                if (columnIndex != placeIds.Length)
                    throw new TravelMatrixUnavailableException("The authoritative travel matrix is invalid.");

                minutes[rowIndex++] = row;
            }

            if (rowIndex != placeIds.Length)
                throw new TravelMatrixUnavailableException("The authoritative travel matrix is invalid.");

            return new TravelMatrix(indexes, minutes);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or JsonException)
        {
            throw new TravelMatrixUnavailableException("The authoritative travel matrix is unavailable.", exception);
        }
    }

    private string ResolvePath()
    {
        var configuredPath = options.Value.TravelTimeMatrixPath;
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            return Path.GetFullPath(Path.IsPathRooted(configuredPath)
                ? configuredPath
                : Path.Combine(environment.ContentRootPath, configuredPath));
        }

        var publishedPath = Path.Combine(environment.ContentRootPath, "atp-data-export", "travel_time_matrix.json");
        return File.Exists(publishedPath)
            ? publishedPath
            : Path.GetFullPath(Path.Combine(
                environment.ContentRootPath, "..", "..", "atp-data-export", "travel_time_matrix.json"));
    }
}
