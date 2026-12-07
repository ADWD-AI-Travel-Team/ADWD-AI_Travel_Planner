using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Application.Shared;
using AITravelPlanner.Application.Auth;
using AITravelPlanner.Application.DTOs;
using AITravelPlanner.Application.Me;
using AITravelPlanner.WebApi.Abstractions;
using AITravelPlanner.WebApi.Contracts.Me;
using AITravelPlanner.WebApi.Shared;
using Domain.Shared;
using MediatR;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;

namespace AITravelPlanner.WebApi.Me;

[Route("me")]
public sealed class MeController(
    ISender sender,
    IAuthService authService,
    IAntiforgery antiforgery,
    IConfiguration configuration,
    ILogger<MeController> logger) : ApiController(sender)
{
    private const string SessionCookieName = "session_id";
    private const string ValidationType = "https://ai-travel.example/problems/validation";
    private const string UnauthenticatedType = "https://ai-travel.example/problems/unauthenticated";
    private const string CsrfType = "https://ai-travel.example/problems/csrf";
    private const string InvalidPaginationType =
        "https://ai-travel.example/problems/invalid-pagination";

    [HttpGet("profile")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(ProfileResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetProfile(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await GetAccountIdAsync(cancellationToken);
        if (accountId is null)
            return Unauthenticated();

        var result = await _sender.Send(
            new GetMemberProfileQuery(accountId.Value),
            cancellationToken);
        return result.IsSuccess
            ? Ok(ToResponse(result.Value))
            : Failure(result);
    }

    [HttpPut("profile/interests")]
    [Consumes("application/json")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(ProfileResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> ReplaceInterests(
        [FromBody] ReplaceProfileInterestsRequest request,
        [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await GetAccountIdAsync(cancellationToken);
        if (accountId is null)
            return Unauthenticated();

        var securityFailure = await ValidateSecurityAsync(csrfToken);
        if (securityFailure is not null)
            return securityFailure;

        var result = await _sender.Send(
            new ReplaceMemberInterestsCommand(accountId.Value, request.Interests),
            cancellationToken);
        return result.IsSuccess
            ? Ok(ToResponse(result.Value))
            : Failure(result);
    }

    [HttpPost("want-to-go")]
    [Consumes("application/json")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(WantToGoEntryResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> AddWantToGo(
        [FromBody] AddWantToGoRequest request,
        [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await GetAccountIdAsync(cancellationToken);
        if (accountId is null)
            return Unauthenticated();

        var securityFailure = await ValidateSecurityAsync(csrfToken);
        if (securityFailure is not null)
            return securityFailure;

        var result = await _sender.Send(
            new AddWantToGoCommand(accountId.Value, request.PlaceId!),
            cancellationToken);
        if (!result.IsSuccess)
            return Failure(result, validationStatus: StatusCodes.Status400BadRequest);

        var response = ToResponse(result.Value);
        return Created(
            $"/me/want-to-go/{Uri.EscapeDataString(response.PlaceId)}",
            response);
    }

    [HttpGet("want-to-go")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(PagedList<WantToGoEntryResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetWantToGo(
        [FromQuery(Name = "page"), Range(1, int.MaxValue)] int? documentedPage,
        [FromQuery(Name = "pageSize"), Range(1, 50)] int? documentedPageSize,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await GetAccountIdAsync(cancellationToken);
        if (accountId is null)
            return Unauthenticated();

        if (!TryParsePagination(
            Request.Query,
            documentedPage,
            documentedPageSize,
            out var pageNumber,
            out var pageSize))
        {
            return CreateProblem(
                StatusCodes.Status400BadRequest,
                InvalidPaginationType,
                "Invalid pagination",
                "The page or page size is invalid.");
        }

        var result = await _sender.Send(
            new GetWantToGoQuery(accountId.Value, pageNumber, pageSize),
            cancellationToken);
        if (!result.IsSuccess)
            return Failure(
                result,
                validationStatus: StatusCodes.Status400BadRequest,
                validationType: InvalidPaginationType,
                validationTitle: "Invalid pagination");

        var page = result.Value;
        return Ok(new PagedList<WantToGoEntryResponse>(
            page.Items.Select(ToResponse).ToList(),
            page.PageNumber,
            page.PageSize,
            page.TotalCount));
    }

    [HttpDelete("want-to-go/{placeId}")]
    [Produces("application/problem+json")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> RemoveWantToGo(
        [FromRoute] string placeId,
        [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await GetAccountIdAsync(cancellationToken);
        if (accountId is null)
            return Unauthenticated();

        var securityFailure = await ValidateSecurityAsync(csrfToken);
        if (securityFailure is not null)
            return securityFailure;

        var result = await _sender.Send(
            new RemoveWantToGoCommand(accountId.Value, placeId),
            cancellationToken);
        if (!result.IsSuccess)
            return Failure(result, validationStatus: StatusCodes.Status400BadRequest);

        return NoContent();
    }

    private async Task<Guid?> GetAccountIdAsync(CancellationToken cancellationToken)
    {
        Request.Cookies.TryGetValue(SessionCookieName, out var sessionId);
        return await authService.GetAccountIdForSessionAsync(sessionId, cancellationToken);
    }

    private async Task<IActionResult?> ValidateSecurityAsync(string? csrfToken)
    {
        if (string.IsNullOrWhiteSpace(csrfToken)
            || !await antiforgery.IsRequestValidAsync(HttpContext))
        {
            return CreateProblem(
                StatusCodes.Status403Forbidden,
                CsrfType,
                "Security validation failed",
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
                    CsrfType,
                    "Security validation failed",
                    "The request origin is not allowed.");
            }
        }

        return null;
    }

    private IActionResult Failure(
        Result result,
        int validationStatus = StatusCodes.Status422UnprocessableEntity,
        string validationType = ValidationType,
        string validationTitle = "Invalid request")
    {
        if (result is IValidationResult validationResult)
        {
            var errors = validationResult.Errors.Select(error => new
            {
                pointer = error.Pointer,
                detail = error.Detail
            });
            return CreateProblem(
                validationStatus,
                validationType,
                validationStatus == StatusCodes.Status422UnprocessableEntity
                    ? "Invalid request"
                    : validationTitle,
                "One or more request fields are invalid.",
                errors);
        }

        var knownError = result.Error.Code is
            "https://ai-travel.example/problems/not-found"
            or "https://ai-travel.example/problems/conflict"
            or InvalidPaginationType;
        if (!knownError)
        {
            logger.LogError(
                "Profile request returned an unexpected application failure: {ErrorCode}",
                result.Error.Code);
        }

        var (status, type, title) = result.Error.Code switch
        {
            "https://ai-travel.example/problems/not-found" =>
                (StatusCodes.Status404NotFound, result.Error.Code, "Not found"),
            "https://ai-travel.example/problems/conflict" =>
                (StatusCodes.Status409Conflict, result.Error.Code, "Conflict"),
            InvalidPaginationType =>
                (StatusCodes.Status400BadRequest, result.Error.Code, "Invalid pagination"),
            _ => (StatusCodes.Status500InternalServerError,
                "https://ai-travel.example/problems/internal",
                "Internal error")
        };
        return CreateProblem(status, type, title, result.Error.Message);
    }

    private IActionResult Unauthenticated()
        => CreateProblem(
            StatusCodes.Status401Unauthorized,
            UnauthenticatedType,
            "Authentication required",
            "A valid session is required.");

    private IActionResult CreateProblem(
        int status,
        string type,
        string title,
        string detail,
        object? extensions = null)
    {
        var problem = new ProblemDetails
        {
            Type = type,
            Title = title,
            Status = status,
            Detail = detail,
            Instance = Request.Path
        };
        if (extensions is not null)
            problem.Extensions["errors"] = extensions;

        return new JsonResult(problem)
        {
            StatusCode = status,
            ContentType = "application/problem+json"
        };
    }

    private static bool TryParsePagination(
        IQueryCollection query,
        int? documentedPage,
        int? documentedPageSize,
        out int pageNumber,
        out int pageSize)
    {
        pageNumber = 1;
        pageSize = 20;
        if (query.Keys.Any(key => key is not ("page" or "pageSize")))
            return false;

        if (query.TryGetValue("page", out var pageValues))
        {
            if (pageValues.Count != 1
                || !int.TryParse(pageValues[0], NumberStyles.None,
                    CultureInfo.InvariantCulture, out var parsedPage)
                || documentedPage != parsedPage)
            {
                return false;
            }

            pageNumber = parsedPage;
        }
        else if (documentedPage is not null)
        {
            return false;
        }

        if (query.TryGetValue("pageSize", out var pageSizeValues))
        {
            if (pageSizeValues.Count != 1
                || !int.TryParse(pageSizeValues[0], NumberStyles.None,
                    CultureInfo.InvariantCulture, out var parsedPageSize)
                || documentedPageSize != parsedPageSize)
            {
                return false;
            }

            pageSize = parsedPageSize;
        }
        else if (documentedPageSize is not null)
        {
            return false;
        }

        return pageNumber >= 1 && pageSize is >= 1 and <= 50;
    }

    private static ProfileResponse ToResponse(MemberProfileDto profile)
        => new(profile.DisplayName, profile.Interests);

    private static WantToGoEntryResponse ToResponse(WantToGoEntryDto entry)
        => new(entry.PlaceId, entry.Name, entry.District, entry.Category, entry.SavedAt);
}
