using System.Text.Json;
using System.Text.Json.Serialization;
using AITravelPlanner.Application.Auth;
using AITravelPlanner.Application.Schedules;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;

namespace AITravelPlanner.WebApi.Controllers;

[Route("schedules/{scheduleId:guid}")]
public sealed class SchedulesController(
    IScheduleSave scheduleSave,
    IAuthService authService,
    IAntiforgery antiforgery,
    IConfiguration configuration)
    : GroupApiControllerBase(authService, antiforgery, configuration)
{
    private static readonly JsonSerializerOptions RequestOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    [HttpPost("save")]
    [EndpointSummary("Validate and save a schedule for its group")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(SaveResult), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(SaveResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [RequestSizeLimit(262144)]
    public async Task<IActionResult> Save(
        Guid scheduleId,
        [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken,
        CancellationToken cancellationToken)
    {
        SetNoStore();
        var caller = await GetCallerAsync(cancellationToken);
        if (caller is null)
            return Failure(401, "unauthenticated", "A valid enabled session is required.");
        if (await ValidateMutationSecurityAsync(csrfToken) is not null)
            return Failure(403, "security-validation-failed", "The security token or request origin is invalid.");
        if (Request.Query.Count > 0 || !Request.HasJsonContentType())
            return Failure(400, "invalid-save-request", "The save request is invalid.");
        JsonDocument document;
        try
        {
            document = await JsonDocument.ParseAsync(Request.Body, cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            return Failure(400, "invalid-save-request", "The save request is invalid.");
        }

        using (document)
        {
            var body = document.RootElement;
            if (body.ValueKind != JsonValueKind.Object
                || body.EnumerateObject().Select(property => property.Name)
                    .Distinct(StringComparer.Ordinal).Count() != body.EnumerateObject().Count()
                || !body.TryGetProperty("revision", out var revisionElement)
                || !revisionElement.TryGetInt64(out var revision)
                || revision < 1)
                return Failure(400, "invalid-save-request", "The save request is invalid.");

            SaveRequest? request;
            try
            {
                request = JsonSerializer.Deserialize<SaveRequest>(body.GetRawText(), RequestOptions);
            }
            catch (JsonException)
            {
                return Failure(400, "invalid-save-request", "The save request is invalid.");
            }

            if (request is null || request.Days is null || request.RemovedPinnedPlaceIds is null)
                return Failure(400, "invalid-save-request", "The save request is invalid.");

            if (!Request.Headers.TryGetValue("Idempotency-Key", out var keyValues)
                || keyValues.Count != 1
                || !Guid.TryParseExact(keyValues[0], "D", out var mutationId))
                return Failure(400, "invalid-idempotency-key", "A canonical UUID Idempotency-Key header is required.");

            var outcome = await scheduleSave.SaveAsync(
                caller.Value.AccountId,
                caller.Value.SessionId,
                scheduleId,
                mutationId,
                request,
                cancellationToken);
            if (!outcome.IsSuccess)
            {
                var problem = Failure(
                    outcome.StatusCode,
                    outcome.Code ?? "save-failed",
                    outcome.Detail ?? "The schedule could not be saved.");
                if (problem is JsonResult { Value: ProblemDetails details })
                {
                    if (outcome.CurrentRevision is { } currentRevision)
                        details.Extensions["currentRevision"] = currentRevision;
                    if (outcome.Violations.Count > 0)
                    {
                        details.Extensions["violations"] = outcome.Violations.Select(violation => new
                        {
                            rule = violation.Rule,
                            code = violation.Code,
                            path = violation.PlaceId,
                            message = violation.Message
                        });
                    }
                }

                return problem;
            }

            return StatusCode(outcome.StatusCode, outcome.Result);
        }
    }

    private JsonResult Failure(int status, string code, string detail)
    {
        var problem = new ProblemDetails
        {
            Type = $"https://ai-travel.example/problems/{code}",
            Title = status switch
            {
                400 => "Invalid request",
                401 => "Authentication required",
                403 => "Forbidden",
                404 => "Not found",
                409 => "Conflict",
                422 => "Unprocessable request",
                429 => "Too many requests",
                503 => "Service unavailable",
                _ => "Internal error"
            },
            Status = status,
            Detail = detail,
            Instance = Request.Path
        };
        problem.Extensions["code"] = code;
        return new JsonResult(problem)
        {
            StatusCode = status,
            ContentType = "application/problem+json"
        };
    }
}
