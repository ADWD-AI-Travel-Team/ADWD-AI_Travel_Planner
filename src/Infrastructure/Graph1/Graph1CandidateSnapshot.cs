using System.Security.Cryptography;
using System.Text.Json;
using AITravelPlanner.Domain.Places;
using AITravelPlanner.Infrastructure.Mcp;

namespace AITravelPlanner.Infrastructure.Graph1;

internal static class Graph1CandidateSnapshot
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static string Fingerprint(IEnumerable<PlaceCatalogRecord> places)
    {
        var records = places.OrderBy(place => place.SourcePlaceId, StringComparer.Ordinal)
            .Select(place => place with { Photos = [] }).ToArray();
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(records, JsonOptions)));
    }

    public static JsonElement Catalog(IEnumerable<PlaceCatalogRecord> places)
        => JsonSerializer.SerializeToElement(places
            .OrderBy(place => place.SourcePlaceId, StringComparer.Ordinal)
            .Select(place => new
            {
                placeId = place.SourcePlaceId,
                place.Name,
                place.Category,
                place.District,
                place.Address,
                place.IndoorOutdoor,
                openingHours = McpToolService.ToMcpOpeningHours(place.OpeningHours
                    ?? throw new InvalidOperationException("The selected place has no opening hours.")),
                priceLevel = place.PriceLevel is >= 1 and <= 4 ? place.PriceLevel : null
            }).ToArray(), JsonOptions);

    public static JsonElement Menu<T>(T menu) => JsonSerializer.SerializeToElement(menu, JsonOptions);
}
