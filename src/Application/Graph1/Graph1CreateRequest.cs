using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AITravelPlanner.Application.Graph1;

public sealed record Graph1CreateRequest(
    Guid IdempotencyKey,
    IReadOnlyList<DateOnly> Dates,
    TimeOnly DailyStart,
    TimeOnly DailyEnd,
    string StartingPlaceId)
{
    public Graph1RequestFingerprint CreateFingerprint()
    {
        var dates = Dates.Select(date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToArray();
        var canonical = JsonSerializer.Serialize(new object[]
        {
            "graph1-request-v1",
            dates,
            DailyStart.ToString("HH:mm", CultureInfo.InvariantCulture),
            DailyEnd.ToString("HH:mm", CultureInfo.InvariantCulture),
            StartingPlaceId
        });
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return new Graph1RequestFingerprint(1, Convert.ToHexString(hash).ToLowerInvariant(), canonical);
    }
}

public sealed record Graph1RequestFingerprint(int Version, string Hash, string CanonicalRequest);
