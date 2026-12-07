using System.Security.Cryptography;
using System.Text;
using AITravelPlanner.Application.Auth;
using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Infrastructure.Auth;

public sealed class AuthService(
    UserManager<User> userManager,
    AppDbContext dbContext,
    IConfiguration configuration) : IAuthService
{
    private readonly TimeSpan _sessionLifetime = TimeSpan.FromMinutes(
        configuration.GetValue("Auth:SessionLifetimeMinutes", 60));

    public async Task<AuthResult> RegisterAsync(
        CreateAccountRequest request,
        CancellationToken cancellationToken)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var displayName = request.DisplayName.Trim();
        var existing = await userManager.FindByEmailAsync(email);
        if (existing is not null)
            return new AuthResult(null, AuthFailure.Conflict);

        var user = new User
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            DisplayName = displayName,
            Status = "active"
        };

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var createResult = await userManager.CreateAsync(user, request.Password);
            if (!createResult.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                return createResult.Errors.Any(error =>
                    error.Code.Contains("Duplicate", StringComparison.OrdinalIgnoreCase))
                    ? new AuthResult(null, AuthFailure.Conflict)
                    : new AuthResult(null, AuthFailure.Internal);
            }

            var session = await CreateSessionAsync(user.Id, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new AuthResult(
                new AuthSessionResponse(
                    user.Id.ToString("D"),
                    user.DisplayName,
                    user.Email!,
                    session.ExpiresAt),
                AuthFailure.None,
                session.Id.ToString("N"));
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(cancellationToken);
            return new AuthResult(null, AuthFailure.Conflict);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            return new AuthResult(null, AuthFailure.Internal);
        }
    }

    public async Task<AuthResult> SignInAsync(
        SignInRequest request,
        CancellationToken cancellationToken)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var user = await userManager.FindByEmailAsync(email);
        if (user is null
            || user.Status != "active"
            || !await userManager.CheckPasswordAsync(user, request.Password))
            return new AuthResult(null, AuthFailure.InvalidCredentials);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var existingSessions = await dbContext.Sessions
                .Where(session => session.AccountId == user.Id
                    && session.RevokedAt == null
                    && session.ExpiresAt > DateTimeOffset.UtcNow)
                .ToArrayAsync(cancellationToken);
            foreach (var existingSession in existingSessions)
                existingSession.RevokedAt = DateTimeOffset.UtcNow;

            var session = await CreateSessionAsync(user.Id, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new AuthResult(
                new AuthSessionResponse(
                    user.Id.ToString("D"),
                    user.DisplayName,
                    user.Email!,
                    session.ExpiresAt),
                AuthFailure.None,
                session.Id.ToString("N"));
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            return new AuthResult(null, AuthFailure.Internal);
        }
    }

    public async Task<bool> RevokeSessionAsync(
        string? sessionId,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParseExact(sessionId, "N", out var sessionGuid))
            return true;

        var tokenHash = HashSessionId(sessionGuid);
        var session = await dbContext.Sessions.FirstOrDefaultAsync(
            item => item.Id == sessionGuid && item.RevokedAt == null,
            cancellationToken);
        if (session is null || !session.TokenHash.SequenceEqual(tokenHash))
            return true;

        session.RevokedAt = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<Guid?> GetAccountIdForSessionAsync(
        string? sessionId,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParseExact(sessionId, "N", out var sessionGuid))
            return null;

        var now = DateTimeOffset.UtcNow;
        var session = await dbContext.Sessions
            .AsNoTracking()
            .Where(item => item.Id == sessionGuid
                && item.RevokedAt == null
                && item.ExpiresAt > now)
            .Select(item => new { item.AccountId, item.TokenHash })
            .SingleOrDefaultAsync(cancellationToken);
        if (session is null
            || !CryptographicOperations.FixedTimeEquals(
                session.TokenHash,
                HashSessionId(sessionGuid)))
        {
            return null;
        }

        var isActive = await dbContext.Users
            .AsNoTracking()
            .AnyAsync(user => user.Id == session.AccountId && user.Status == "active",
                cancellationToken);
        return isActive ? session.AccountId : null;
    }

    private async Task<Session> CreateSessionAsync(
        Guid accountId,
        CancellationToken cancellationToken)
    {
        var sessionId = Guid.NewGuid();
        var session = new Session
        {
            Id = sessionId,
            AccountId = accountId,
            TokenHash = HashSessionId(sessionId),
            ExpiresAt = DateTimeOffset.UtcNow.Add(_sessionLifetime)
        };
        dbContext.Sessions.Add(session);
        await dbContext.SaveChangesAsync(cancellationToken);
        return session;
    }

    private static byte[] HashSessionId(Guid sessionId)
        => SHA256.HashData(Encoding.UTF8.GetBytes(sessionId.ToString("N")));
}
