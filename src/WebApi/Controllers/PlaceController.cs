using System.Globalization;
using Application.Shared;
using AITravelPlanner.Application.Auth;
using AITravelPlanner.Application.DTOs;
using AITravelPlanner.Application.Place;
using AITravelPlanner.WebApi.Abstractions;
using AITravelPlanner.WebApi.Contracts.Place;
using Domain.Shared;
using MediatR;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;

namespace AITravelPlanner.WebApi.Place;

[Route("place")]
public sealed class PlaceController(
    ISender sender,
    IAuthService authService,
    IAntiforgery antiforgery,
    IConfiguration configuration,
    ILogger<PlaceController> logger) : ApiController(sender)
{
    private const string SessionCookieName = "session_id";
    private const string ValidationType = "https://ai-travel.example/problems/validation";
    private const string UnauthenticatedType = "https://ai-travel.example/problems/unauthenticated";
    private const string CsrfType = "https://ai-travel.example/problems/csrf";
    private const string InvalidPaginationType =
        "https://ai-travel.example/problems/invalid-pagination";

    [HttpPost("check-ins")]
    [Consumes("application/json")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(CheckInResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(CheckInResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> CreateCheckIn(
        [FromBody] CreateCheckInRequest request,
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
            new CreateCheckInCommand(accountId.Value, request.PlaceId!),
            cancellationToken);
        if (!result.IsSuccess)
            return Failure(
                result,
                validationStatus: StatusCodes.Status400BadRequest,
                validationTitle: "Invalid request");

        var response = ToResponse(result.Value.CheckIn);
        return result.Value.Created
            ? StatusCode(StatusCodes.Status201Created, response)
            : Ok(response);
    }

    [HttpGet("visited-places")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(PagedList<VisitedPlaceResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetVisitedPlaces(
        [FromQuery(Name = "page")] int? documentedPage,
        [FromQuery(Name = "pageSize")] int? documentedPageSize,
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
            new GetVisitedPlacesQuery(accountId.Value, pageNumber, pageSize),
            cancellationToken);
        if (!result.IsSuccess)
        {
            return Failure(
                result,
                validationStatus: StatusCodes.Status400BadRequest,
                validationType: InvalidPaginationType,
                validationTitle: "Invalid pagination");
        }

        return Ok(ToResponse(result.Value));
    }

    [HttpPut("reviews/{placeId}")]
    [Consumes("application/json")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(PlaceReviewResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(PlaceReviewResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> SaveReview(
        [FromRoute] string placeId,
        [FromBody] SavePlaceReviewRequest request,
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
            new UpsertPlaceReviewCommand(accountId.Value, placeId, request.Rating),
            cancellationToken);
        if (!result.IsSuccess)
            return Failure(result);

        var response = ToResponse(result.Value.Review);
        return result.Value.Created
            ? StatusCode(StatusCodes.Status201Created, response)
            : Ok(response);
    }

    private async Task<Guid?> GetAccountIdAsync(CancellationToken cancellationToken)
    {
        Request.Cookies.TryGetValue(SessionCookieName, out var sessionId);
        return await authService.GetAccountIdForSessionAsync(sessionId, cancellationToken);
    }

    private async Task<JsonResult?> ValidateSecurityAsync(string? csrfToken)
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

    private JsonResult Failure(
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
                validationTitle,
                "One or more request fields are invalid.",
                errors);
        }

        var expectedError = result.Error.Code is
            "https://ai-travel.example/problems/not-found"
            or "https://ai-travel.example/problems/forbidden"
            or InvalidPaginationType;
        if (!expectedError && result.Error.Code != "https://ai-travel.example/problems/internal")
        {
            logger.LogError(
                "Place request returned an unexpected application failure: {ErrorCode}",
                result.Error.Code);
        }

        var (status, type, title) = result.Error.Code switch
        {
            "https://ai-travel.example/problems/not-found" =>
                (StatusCodes.Status404NotFound, result.Error.Code, "Not found"),
            "https://ai-travel.example/problems/forbidden" =>
                (StatusCodes.Status403Forbidden, result.Error.Code, "Forbidden"),
            InvalidPaginationType =>
                (StatusCodes.Status400BadRequest, result.Error.Code, "Invalid pagination"),
            _ => (StatusCodes.Status500InternalServerError,
                "https://ai-travel.example/problems/internal",
                "Internal error")
        };
        return CreateProblem(status, type, title, result.Error.Message);
    }

    private JsonResult Unauthenticated()
        => CreateProblem(
            StatusCodes.Status401Unauthorized,
            UnauthenticatedType,
            "Authentication required",
            "A valid session is required.");

    private JsonResult CreateProblem(
        int status,
        string type,
        string title,
        string detail,
        object? errors = null)
    {
        var problem = new ProblemDetails
        {
            Type = type,
            Title = title,
            Status = status,
            Detail = detail,
            Instance = Request.Path
        };
        if (errors is not null)
            problem.Extensions["errors"] = errors;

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

    private static CheckInResponse ToResponse(CheckInDto checkIn)
        => new(checkIn.Id, checkIn.PlaceId, checkIn.CheckedInAt);

    private static PlaceReviewResponse ToResponse(ReviewDto review)
        => new(review.PlaceId, review.Rating, review.CreatedAt, review.UpdatedAt);

    private static PagedList<VisitedPlaceResponse> ToResponse(
        PagedList<VisitedPlaceDto> page)
        => new(
            page.Items.Select(item => new VisitedPlaceResponse(
                item.PlaceId,
                item.Name,
                item.District,
                item.Category,
                item.Latitude,
                item.Longitude,
                item.FirstCheckedInAt,
                item.LastCheckedInAt,
                item.Review is null
                    ? null
                    : new VisitedPlaceReviewResponse(
                        item.Review.Rating,
                        item.Review.UpdatedAt))).ToList(),
            page.PageNumber,
            page.PageSize,
            page.TotalCount);
}
