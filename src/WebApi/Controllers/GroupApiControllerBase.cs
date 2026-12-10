using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using AITravelPlanner.Application.Auth;
using AITravelPlanner.Application.Groups;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;

namespace AITravelPlanner.WebApi.Controllers;

[ApiController]
public abstract class GroupApiControllerBase(
    IAuthService authService,
    IAntiforgery antiforgery,
    IConfiguration configuration) : ControllerBase
{
    private const string SessionCookieName = "session_id";
    private const string ValidationType = "https://ai-travel.example/problems/validation";
    private const string UnauthenticatedType = "https://ai-travel.example/problems/unauthenticated";
    private const string CsrfType = "https://ai-travel.example/problems/csrf";
    private const string ForbiddenType = "https://ai-travel.example/problems/forbidden";
    private const string NotFoundType = "https://ai-travel.example/problems/not-found";
    private const string ConflictType = "https://ai-travel.example/problems/conflict";
    private const string InternalType = "https://ai-travel.example/problems/internal";
    private static readonly JsonSerializerOptions FingerprintOptions =
        new(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = false,
            AllowDuplicateProperties = false
        };
    private static readonly JsonSerializerOptions RequestOptions =
        new(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = false,
            AllowDuplicateProperties = false,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
        };

    protected void SetNoStore()
        => Response.Headers.CacheControl = "no-store";

    protected async Task<(Guid AccountId, Guid SessionId)?> GetCallerAsync(
        CancellationToken cancellationToken)
    {
        Request.Cookies.TryGetValue(SessionCookieName, out var sessionToken);
        var accountId = await authService.GetAccountIdForSessionAsync(
            sessionToken,
            cancellationToken);
        return accountId is not null
            && Guid.TryParseExact(sessionToken, "N", out var sessionId)
                ? (accountId.Value, sessionId)
                : null;
    }

    protected async Task<IActionResult?> ValidateMutationSecurityAsync(string? csrfToken)
    {
        if (string.IsNullOrWhiteSpace(csrfToken)
            || !await antiforgery.IsRequestValidAsync(HttpContext))
        {
            return CreateProblem(
                StatusCodes.Status403Forbidden,
                "security-validation-failed",
                "The anti-forgery token is missing or invalid.");
        }

        if (Request.Headers.TryGetValue("Origin", out var origin))
        {
            var allowedOrigin = configuration["Auth:FrontendOrigin"];
            if (string.IsNullOrWhiteSpace(allowedOrigin)
                || !string.Equals(origin.ToString(), allowedOrigin, StringComparison.Ordinal))
            {
                return CreateProblem(
                    StatusCodes.Status403Forbidden,
                    "security-validation-failed",
                    "The request origin is not allowed.");
            }
        }

        return null;
    }

    protected IActionResult? RejectUnknownQuery()
        => Request.Query.Count == 0
            ? null
            : CreateProblem(
                StatusCodes.Status400BadRequest,
                "unknown-query",
                "This endpoint does not accept query parameters.");

    protected IActionResult? RejectUnexpectedBody()
        => Request.ContentLength is > 0
            || Request.Headers.ContainsKey("Transfer-Encoding")
                ? CreateProblem(
                    StatusCodes.Status400BadRequest,
                    "invalid-json",
                    "This endpoint does not accept a request body.")
                : null;

    protected bool TryDeserializeBody<T>(
        JsonElement body,
        IReadOnlySet<string> allowedProperties,
        out T? request,
        out IActionResult? error)
    {
        request = default;
        error = null;
        if (body.ValueKind != JsonValueKind.Object)
        {
            error = CreateProblem(
                StatusCodes.Status400BadRequest,
                "invalid-json",
                "The request body must be a JSON object.");
            return false;
        }

        var properties = body.EnumerateObject().ToArray();
        if (properties
            .GroupBy(property => property.Name, StringComparer.Ordinal)
            .Any(group => group.Count() > 1))
        {
            error = CreateProblem(
                StatusCodes.Status400BadRequest,
                "invalid-json",
                "Duplicate JSON properties are not allowed.");
            return false;
        }

        if (properties.Any(property => !allowedProperties.Contains(property.Name)))
        {
            error = CreateProblem(
                StatusCodes.Status400BadRequest,
                "unknown-property",
                "The request contains an unknown property.");
            return false;
        }

        try
        {
            request = JsonSerializer.Deserialize<T>(body.GetRawText(), RequestOptions);
            if (request is not null)
                return true;
        }
        catch (JsonException)
        {
            error = CreateProblem(
                StatusCodes.Status400BadRequest,
                "invalid-json",
                "The request body does not match the expected JSON shape.");
            return false;
        }

        error = CreateProblem(
            StatusCodes.Status400BadRequest,
            "invalid-json",
            "The request body must contain a JSON object.");
        return false;
    }

    protected bool TryReadMutationContext(
        string operationScope,
        object canonicalBody,
        out GroupMutationContext? mutation,
        out IActionResult? error)
    {
        mutation = null;
        error = null;
        if (!Request.Headers.TryGetValue("Idempotency-Key", out var headerValues)
            || headerValues.Count != 1
            || !Guid.TryParseExact(headerValues[0], "D", out var key)
            || !string.Equals(
                headerValues[0],
                key.ToString("D"),
                StringComparison.Ordinal))
        {
            error = CreateProblem(
                StatusCodes.Status400BadRequest,
                "invalid-idempotency-key",
                "A canonical UUID Idempotency-Key header is required.");
            return false;
        }

        mutation = new GroupMutationContext(
            key,
            operationScope,
            SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                canonicalBody,
                FingerprintOptions)));
        return true;
    }

    protected IActionResult MapFailure<T>(GroupOperationResult<T> result)
    {
        var problemType = result.StatusCode switch
        {
            StatusCodes.Status400BadRequest or StatusCodes.Status422UnprocessableEntity =>
                ValidationType,
            StatusCodes.Status401Unauthorized => UnauthenticatedType,
            StatusCodes.Status403Forbidden when result.Code == "security-validation-failed" =>
                CsrfType,
            StatusCodes.Status403Forbidden => ForbiddenType,
            StatusCodes.Status404NotFound => NotFoundType,
            StatusCodes.Status409Conflict => ConflictType,
            _ => InternalType
        };
        var problem = new ProblemDetails
        {
            Type = problemType,
            Title = result.StatusCode switch
            {
                StatusCodes.Status400BadRequest => "Invalid request",
                StatusCodes.Status401Unauthorized => "Authentication required",
                StatusCodes.Status403Forbidden when result.Code == "security-validation-failed" =>
                    "Security validation failed",
                StatusCodes.Status403Forbidden => "Forbidden",
                StatusCodes.Status404NotFound => "Not found",
                StatusCodes.Status409Conflict => "Conflict",
                StatusCodes.Status422UnprocessableEntity => "Invalid request",
                _ => "Internal error"
            },
            Status = result.StatusCode,
            Detail = result.Detail,
            Instance = Request.Path
        };
        problem.Extensions["code"] = result.Code;
        if (result.CurrentRevision is not null)
            problem.Extensions["currentRevision"] = result.CurrentRevision.Value;
        if (result.Errors is { Count: > 0 })
        {
            problem.Extensions["errors"] = result.Errors
                .GroupBy(item => item.Pointer.TrimStart('/'), StringComparer.Ordinal)
                .ToDictionary(
                    group => group.Key,
                    group => group.Select(item => item.Detail).ToArray(),
                    StringComparer.Ordinal);
        }

        return new JsonResult(problem)
        {
            StatusCode = result.StatusCode,
            ContentType = "application/problem+json"
        };
    }

    protected IActionResult CreateProblem(int statusCode, string code, string detail)
        => MapFailure(GroupOperationResult<bool>.Failure(statusCode, code, detail));
}
