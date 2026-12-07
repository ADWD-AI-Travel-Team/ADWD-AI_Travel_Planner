namespace AITravelPlanner.Application.Auth;

/// <summary>Owns account authentication and database-backed sessions.</summary>
public interface IAuthService
{
    Task<AuthResult> RegisterAsync(CreateAccountRequest request, CancellationToken cancellationToken);
    Task<AuthResult> SignInAsync(SignInRequest request, CancellationToken cancellationToken);
    Task<Guid?> GetAccountIdForSessionAsync(
        string? sessionId,
        CancellationToken cancellationToken);
    Task<bool> RevokeSessionAsync(string? sessionId, CancellationToken cancellationToken);
}
