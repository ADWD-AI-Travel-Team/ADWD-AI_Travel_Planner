using System.Net.Mail;
using System.Text.Json;
using System.Text.Json.Serialization;
using AITravelPlanner.Application.Auth;
using AITravelPlanner.WebApi.Abstractions;
using Domain.Shared;
using MediatR;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AITravelPlanner.WebApi.Auth;

[Route("auth")]
public sealed class AuthController(
    ISender sender,
    IAuthService authService,
    IAuthAttemptLimiter attemptLimiter,
    IAntiforgery antiforgery,
    IConfiguration configuration,
    ILogger<AuthController> logger) : ApiController(sender)
{
    private const string SessionCookieName = "session_id";

    [HttpGet("csrf")]
    [AllowAnonymous]
    [Produces("application/json")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult GetCsrfToken()
    {
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        Response.Headers.CacheControl = "no-store";
        return Ok(new { requestToken = tokens.RequestToken });
    }

    [HttpPost("accounts")]
    [AllowAnonymous]
    [Consumes("application/json")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> Register(
        [FromBody] CreateAccountRequest request,
        [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var securityFailure = await ValidateSecurityAsync(csrfToken);
        if (securityFailure is not null)
            return securityFailure;

        var validationErrors = ValidateRegistration(request);
        if (validationErrors.Length > 0)
            return HandleFailure(CreateValidationResult(validationErrors));

        var email = request.Email.Trim().ToLowerInvariant();
        if (!attemptLimiter.TryPermit(
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            email))
        {
            Response.Headers.RetryAfter = "900";
            return CreateProblem(
                StatusCodes.Status429TooManyRequests,
                "rate-limited",
                "Too many requests",
                "Too many registration attempts. Please try again later.");
        }

        var result = await authService.RegisterAsync(request, cancellationToken);
        if (result.Failure == AuthFailure.Conflict)
        {
            return CreateProblem(
                StatusCodes.Status409Conflict,
                "conflict",
                "Email already registered",
                "An account already exists for this email.");
        }

        if (result.Failure != AuthFailure.None || result.Session is null || result.SessionId is null)
        {
            return CreateProblem(
                StatusCodes.Status500InternalServerError,
                "internal",
                "Internal error",
                "An unexpected error occurred.");
        }

        SetSessionCookie(result.SessionId, result.Session.SessionExpiresAt);
        return StatusCode(StatusCodes.Status201Created, result.Session);
    }

    [HttpPost("sessions")]
    [AllowAnonymous]
    [Consumes("application/json")]
    [Produces("application/problem+json")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> SignIn(
        [FromBody] SignInRequest request,
        [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var securityFailure = await ValidateSecurityAsync(csrfToken);
        if (securityFailure is not null)
            return securityFailure;

        var validationErrors = ValidateSignIn(request);
        if (validationErrors.Length > 0)
            return HandleFailure(CreateValidationResult(validationErrors));

        var email = request.Email.Trim().ToLowerInvariant();
        if (!attemptLimiter.TryPermit(
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            email))
        {
            Response.Headers.RetryAfter = "900";
            return CreateProblem(
                StatusCodes.Status429TooManyRequests,
                "rate-limited",
                "Too many requests",
                "Too many sign-in attempts. Please try again later.");
        }

        var result = await authService.SignInAsync(request, cancellationToken);
        if (result.Failure == AuthFailure.InvalidCredentials)
        {
            return CreateProblem(
                StatusCodes.Status401Unauthorized,
                "invalid-credentials",
                "Invalid credentials",
                "Email or password is incorrect.");
        }

        if (result.Failure != AuthFailure.None || result.SessionId is null)
        {
            return CreateProblem(
                StatusCodes.Status500InternalServerError,
                "internal",
                "Internal error",
                "An unexpected error occurred.");
        }

        SetSessionCookie(
            result.SessionId,
            result.Session?.SessionExpiresAt ?? DateTimeOffset.UtcNow.AddHours(1));
        return StatusCode(StatusCodes.Status200OK);
    }

    [HttpDelete("session")]
    [AllowAnonymous]
    [Produces("application/problem+json")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> SignOut(
        [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var securityFailure = await ValidateSecurityAsync(csrfToken);
        if (securityFailure is not null)
            return securityFailure;

        HttpContext.Request.Cookies.TryGetValue(SessionCookieName, out var sessionId);
        try
        {
            var revoked = await authService.RevokeSessionAsync(sessionId, cancellationToken);
            if (!revoked)
            {
                return CreateProblem(
                    StatusCodes.Status500InternalServerError,
                    "internal",
                    "Internal error",
                    "An unexpected error occurred.");
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not revoke the current session.");
            return CreateProblem(
                StatusCodes.Status500InternalServerError,
                "internal",
                "Internal error",
                "An unexpected error occurred.");
        }

        Response.Cookies.Append(SessionCookieName, string.Empty, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = AuthCookiePolicy.SameSite,
            Path = "/",
            Expires = DateTimeOffset.UnixEpoch,
            MaxAge = TimeSpan.Zero
        });
        return NoContent();
    }

    private async Task<IActionResult?> ValidateSecurityAsync(string? csrfToken)
    {
        if (string.IsNullOrWhiteSpace(csrfToken)
            || !await antiforgery.IsRequestValidAsync(HttpContext))
        {
            return CreateProblem(
                StatusCodes.Status403Forbidden,
                "csrf",
                "Security validation failed",
                "The anti-forgery token is missing or invalid.");
        }

        if (Request.Headers.TryGetValue("Origin", out var origin))
        {
            var requestOrigin = origin.ToString();
            var frontendOrigin = configuration["Auth:FrontendOrigin"];
            var adminOrigin = configuration["Auth:AdminOrigin"];
            var isAllowed = (!string.IsNullOrWhiteSpace(frontendOrigin)
                    && string.Equals(requestOrigin, frontendOrigin, StringComparison.Ordinal))
                || (!string.IsNullOrWhiteSpace(adminOrigin)
                    && string.Equals(requestOrigin, adminOrigin, StringComparison.Ordinal));
            if (!isAllowed)
            {
                return CreateProblem(
                    StatusCodes.Status403Forbidden,
                    "csrf",
                    "Security validation failed",
                    "The request origin is not allowed.");
            }
        }

        return null;
    }

    private static ValidationError[] ValidateRegistration(CreateAccountRequest request)
    {
        var errors = new List<ValidationError>();
        if (!IsStringLengthValid(request.DisplayName?.Trim() ?? string.Empty, 1, 100))
            errors.Add(new("/displayName", "Display name must contain 1 to 100 Unicode characters."));
        if (!IsValidEmail(request.Email))
            errors.Add(new("/email", "Email must contain 3 to 254 characters and use valid email syntax."));
        if (!IsValidPassword(request.Password))
            errors.Add(new("/password", "Password must contain 12 to 128 characters, a letter, and a digit."));
        return errors.ToArray();
    }

    private static ValidationError[] ValidateSignIn(SignInRequest request)
    {
        var errors = new List<ValidationError>();
        if (!IsValidEmail(request.Email))
            errors.Add(new("/email", "Email must contain 3 to 254 characters and use valid email syntax."));
        if (!IsValidPassword(request.Password))
            errors.Add(new("/password", "Password must contain 12 to 128 characters, a letter, and a digit."));
        return errors.ToArray();
    }

    private static bool IsValidEmail(string? email)
    {
        if (email is null)
            return false;
        email = email.Trim();
        if (!IsStringLengthValid(email, 3, 254))
            return false;
        try
        {
            var parsed = new MailAddress(email);
            return string.Equals(parsed.Address, email, StringComparison.OrdinalIgnoreCase);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static bool IsValidPassword(string? password)
        => password is not null
            && IsStringLengthValid(password, 12, 128)
            && password.Any(char.IsLetter)
            && password.Any(char.IsDigit);

    private static bool IsStringLengthValid(string value, int minimum, int maximum)
    {
        var count = value.EnumerateRunes().Count();
        return count >= minimum && count <= maximum;
    }

    private static Result<AuthSessionResponse> CreateValidationResult(ValidationError[] errors)
        => Result.Failure<AuthSessionResponse>(
            new Error(
                "https://ai-travel.example/problems/validation",
                "One or more fields are invalid.",
                "Invalid request"),
            errors);

    private JsonResult CreateProblem(
        int status,
        string slug,
        string title,
        string detail)
        => new(new ProblemDetails
        {
            Type = $"https://ai-travel.example/problems/{slug}",
            Title = title,
            Status = status,
            Detail = detail,
            Instance = Request.Path
        })
        {
            StatusCode = status,
            ContentType = "application/problem+json"
        };

    private void SetSessionCookie(string sessionId, DateTimeOffset expiresAt)
        => Response.Cookies.Append(SessionCookieName, sessionId, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = AuthCookiePolicy.SameSite,
            Path = "/",
            Expires = expiresAt
        });
}
