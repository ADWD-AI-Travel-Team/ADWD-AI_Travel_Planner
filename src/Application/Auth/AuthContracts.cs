namespace AITravelPlanner.Application.Auth;

/// <summary>Payload for creating an account and session.</summary>
public sealed record CreateAccountRequest
{
    public required string DisplayName { get; init; }
    public required string Email { get; init; }
    public required string Password { get; init; }
}

/// <summary>Payload for signing in with email and password.</summary>
public sealed record SignInRequest
{
    public required string Email { get; init; }
    public required string Password { get; init; }
}

/// <summary>Account and session values returned after registration.</summary>
public sealed record AuthSessionResponse(
    string AccountId,
    string DisplayName,
    string Email,
    DateTimeOffset SessionExpiresAt);

public enum AuthFailure
{
    None,
    InvalidCredentials,
    Conflict,
    Internal
}

/// <summary>Result of a registration or sign-in operation.</summary>
public sealed record AuthResult(
    AuthSessionResponse? Session,
    AuthFailure Failure,
    string? SessionId = null);
