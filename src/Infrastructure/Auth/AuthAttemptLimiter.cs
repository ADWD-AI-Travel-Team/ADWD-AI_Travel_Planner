using System.Collections.Concurrent;
using AITravelPlanner.Application.Auth;

namespace Infrastructure.Auth;

public sealed class AuthAttemptLimiter : IAuthAttemptLimiter
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(15);
    private readonly ConcurrentDictionary<string, ConcurrentQueue<DateTimeOffset>> _ipAttempts = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, ConcurrentQueue<DateTimeOffset>> _emailAttempts = new(StringComparer.Ordinal);

    public bool TryPermit(string ipAddress, string normalizedEmail)
    {
        var now = DateTimeOffset.UtcNow;
        return TryPermitQueue(_ipAttempts, $"ip:{ipAddress}", now, 10)
            && TryPermitQueue(_emailAttempts, $"email:{normalizedEmail}", now, 20);
    }

    private static bool TryPermitQueue(
        ConcurrentDictionary<string, ConcurrentQueue<DateTimeOffset>> attempts,
        string key,
        DateTimeOffset now,
        int limit)
    {
        var queue = attempts.GetOrAdd(key, _ => new ConcurrentQueue<DateTimeOffset>());
        while (queue.TryPeek(out var timestamp) && timestamp <= now - Window)
            queue.TryDequeue(out _);

        if (queue.Count >= limit)
            return false;

        queue.Enqueue(now);
        return true;
    }
}
