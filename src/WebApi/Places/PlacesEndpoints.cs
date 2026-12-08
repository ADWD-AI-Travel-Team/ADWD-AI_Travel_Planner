using AITravelPlanner.Application.Places;
using Microsoft.Net.Http.Headers;

namespace AITravelPlanner.WebApi.Places;

public static class PlacesEndpoints
{
    private const string InvalidQueryType = "urn:travel-planner:problem:invalid-query";
    private const string NotAcceptableType = "urn:travel-planner:problem:not-acceptable";
    private const string CatalogUnavailableType = "urn:travel-planner:problem:catalog-unavailable";
    private const string InternalErrorType = "urn:travel-planner:problem:internal-error";
    private const string NotFoundType = "urn:travel-planner:problem:not-found";

    public static void MapPlaces(this WebApplication app)
    {
        app.MapGet("/places/filters", async (
            HttpContext context,
            ListPlaces useCase,
            ILoggerFactory loggerFactory) =>
        {
            SetNoStore(context);
            if (!AcceptsJson(context.Request))
            {
                return NotAcceptable(context);
            }

            if (context.Request.Query.Count > 0)
            {
                return InvalidQuery(context, new Dictionary<string, string[]>
                {
                    ["query"] = ["This endpoint does not accept query parameters."]
                });
            }

            return await ExecuteReadAsync(
                context,
                token => useCase.GetFiltersAsync(token),
                loggerFactory,
                response => Results.Json(response));
        })
        .AllowAnonymous()
        .WithName("GetPlaceFilters")
        .WithSummary("Get public place filter options")
        .WithDescription("Returns public category and district options and all four supported price levels.")
        .Produces<PlaceFiltersResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status406NotAcceptable)
        .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
        .ProducesProblem(StatusCodes.Status500InternalServerError);

        app.MapGet("/places", async (
            HttpContext context,
            ListPlaces useCase,
            ILoggerFactory loggerFactory) =>
        {
            SetNoStore(context);
            if (!AcceptsJson(context.Request))
            {
                return NotAcceptable(context);
            }

            var (query, errors) = PlacesQueryParser.Parse(context.Request.Query);
            if (errors.Count > 0)
            {
                return InvalidQuery(context, errors);
            }

            return await ExecuteReadAsync(
                context,
                token => useCase.ExecuteAsync(query, token),
                loggerFactory,
                response => Results.Json(response));
        })
        .AllowAnonymous()
        .WithName("GetPlaces")
        .WithSummary("Search public places")
        .WithDescription("Lists public HCMC places with exact filters, planning eligibility, availability-window overlap, and pagination.")
        .Produces<PlacesPage>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status406NotAcceptable)
        .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
        .ProducesProblem(StatusCodes.Status500InternalServerError);

        app.MapGet("/places/{placeId}", async (
            HttpContext context,
            string placeId,
            ListPlaces useCase,
            ILoggerFactory loggerFactory) =>
        {
            SetNoStore(context);
            if (!AcceptsJson(context.Request))
            {
                return NotAcceptable(context);
            }

            if (context.Request.Query.Count > 0)
            {
                return InvalidQuery(context, new Dictionary<string, string[]>
                {
                    ["query"] = ["This endpoint does not accept query parameters."]
                });
            }

            return await ExecuteReadAsync(
                context,
                token => useCase.GetDetailAsync(placeId, token),
                loggerFactory,
                response => response is null
                    ? Problem(context, StatusCodes.Status404NotFound, NotFoundType,
                        "Place not found", "The requested place was not found.")
                    : Results.Json(response));
        })
        .AllowAnonymous()
        .WithName("GetPlaceDetail")
        .WithSummary("Get public place details")
        .WithDescription("Returns complete public detail for a stable source place ID.")
        .Produces<PlaceDetailResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status406NotAcceptable)
        .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
        .ProducesProblem(StatusCodes.Status500InternalServerError);
    }

    private static async Task<IResult> ExecuteReadAsync<T>(
        HttpContext context,
        Func<CancellationToken, Task<T>> read,
        ILoggerFactory loggerFactory,
        Func<T, IResult> success)
    {
        try
        {
            return success(await read(context.RequestAborted));
        }
        catch (PlaceCatalogUnavailableException)
        {
            return Problem(context, StatusCodes.Status503ServiceUnavailable,
                CatalogUnavailableType, "Catalog unavailable", "The place catalog is temporarily unavailable.");
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            loggerFactory.CreateLogger("Places").LogError(
                exception,
                "Unexpected failure while serving {PlacePath}.",
                context.Request.Path);
            return Problem(context, StatusCodes.Status500InternalServerError,
                InternalErrorType, "Internal error",
                "An unexpected error occurred. Please try again later.");
        }
    }

    private static bool AcceptsJson(HttpRequest request)
    {
        var accepted = request.GetTypedHeaders().Accept;
        if (accepted is null || accepted.Count == 0)
        {
            return true;
        }

        var matching = accepted
            .Select(header => (Header: header, Specificity: GetJsonSpecificity(header.MediaType.Value)))
            .Where(item => item.Specificity >= 0)
            .ToArray();
        if (matching.Length == 0)
        {
            return false;
        }

        var highestSpecificity = matching.Max(item => item.Specificity);
        return matching
            .Where(item => item.Specificity == highestSpecificity)
            .Max(item => item.Header.Quality ?? 1) > 0;
    }

    private static int GetJsonSpecificity(string? mediaType)
    {
        if (string.Equals(mediaType, "application/json", StringComparison.OrdinalIgnoreCase))
        {
            return 2;
        }

        if (string.Equals(mediaType, "application/*", StringComparison.OrdinalIgnoreCase))
        {
            return 1;
        }

        return string.Equals(mediaType, "*/*", StringComparison.OrdinalIgnoreCase) ? 0 : -1;
    }

    private static IResult InvalidQuery(
        HttpContext context,
        IReadOnlyDictionary<string, string[]> errors)
        => Results.Json(new
        {
            type = InvalidQueryType,
            title = "Invalid query",
            status = StatusCodes.Status400BadRequest,
            detail = "One or more query parameters are invalid.",
            instance = context.Request.Path.Value ?? "/places",
            errors
        }, statusCode: StatusCodes.Status400BadRequest,
            contentType: "application/problem+json");

    private static IResult NotAcceptable(HttpContext context)
        => Problem(context, StatusCodes.Status406NotAcceptable, NotAcceptableType,
            "Not acceptable", "The request does not accept the JSON success representation.");

    private static IResult Problem(
        HttpContext context,
        int statusCode,
        string type,
        string title,
        string detail)
        => Results.Json(new
        {
            type,
            title,
            status = statusCode,
            detail,
            instance = context.Request.Path.Value ?? "/places"
        }, statusCode: statusCode, contentType: "application/problem+json");

    private static void SetNoStore(HttpContext context)
        => context.Response.Headers.CacheControl = "no-store";
}
