namespace AITravelPlanner.Application.Auth;

/// <summary>Enforces rolling authentication attempt limits.</summary>
public interface IAuthAttemptLimiter
{
    bool TryPermit(string ipAddress, string normalizedEmail);
}
