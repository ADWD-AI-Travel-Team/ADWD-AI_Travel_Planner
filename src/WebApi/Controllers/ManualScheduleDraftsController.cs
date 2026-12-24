using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using AITravelPlanner.Application.Auth;
using AITravelPlanner.Application.Schedules;
using Application.Abstractions.Storage;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;

namespace AITravelPlanner.WebApi.Controllers;

[Route("schedules/manual-drafts")]
public sealed class ManualScheduleDraftsController(
    IScheduleDraftStore drafts,
    IAuthService authService,
    IAntiforgery antiforgery,
    IConfiguration configuration)
    : GroupApiControllerBase(authService, antiforgery, configuration)
{
    private static readonly JsonSerializerOptions RequestOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    [HttpPost]
    [EndpointSummary("Create an empty private draft for manual planning")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [RequestSizeLimit(262144)]
    public async Task<IActionResult> Create(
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
            return Failure(400, "invalid-draft-request", "The manual draft request is invalid.");

        JsonDocument document;
        try
        {
            document = await JsonDocument.ParseAsync(Request.Body, cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            return Failure(400, "invalid-draft-request", "The manual draft request is invalid.");
        }

        using (document)
        {
            if (!TryReadBody(document.RootElement, out var request, out var error))
                return error!;

            var outcome = await drafts.CreateManualAsync(
                caller.Value.AccountId, caller.Value.SessionId, request, cancellationToken);
            if (!outcome.IsSuccess)
                return Failure(outcome.StatusCode, outcome.Code!, outcome.Detail!);

            var draft = outcome.Draft!;
            return StatusCode(outcome.StatusCode, new
            {
                scheduleId = draft.ScheduleId,
                creationMode = "manual",
                runId = (Guid?)null,
                revision = draft.Revision,
                savedRevision = draft.SavedRevision,
                days = JsonDocument.Parse(draft.Days).RootElement,
                removedPinnedPlaceIds = JsonDocument.Parse(draft.RemovedPinnedPlaceIds).RootElement
            });
        }
    }

    private static bool TryReadBody(
        JsonElement body,
        out ManualDraftCreateRequest request,
        out IActionResult? error)
    {
        request = default!;
        error = null;
        if (body.ValueKind != JsonValueKind.Object)
        {
            error = Invalid();
            return false;
        }

        ManualDraftBody? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize<ManualDraftBody>(body.GetRawText(), RequestOptions);
        }
        catch (JsonException)
        {
            error = Invalid();
            return false;
        }

        if (parsed is null
            || !Guid.TryParseExact(parsed.GroupId, "D", out var groupId)
            || parsed.GroupId != groupId.ToString("D")
            || parsed.Dates is null or { Length: < 1 or > 7 }
            || parsed.Hours is null)
        {
            error = Invalid();
            return false;
        }

        var dates = new HashSet<string>(StringComparer.Ordinal);
        foreach (var date in parsed.Dates)
        {
            if (date is null
                || !DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out _)
                || !dates.Add(date))
            {
                error = Invalid();
                return false;
            }
        }

        if (!TimeOnly.TryParseExact(parsed.Hours.From, "HH:mm", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var from)
            || !TimeOnly.TryParseExact(parsed.Hours.To, "HH:mm", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var to)
            || from >= to
            || parsed.StartingPoint is { Length: 0 })
        {
            error = Invalid();
            return false;
        }

        request = new ManualDraftCreateRequest(groupId, parsed.Dates, from, to, parsed.StartingPoint);
        return true;
    }

    private static JsonResult Invalid()
        => Failure(400, "invalid-draft-request", "The manual draft request is invalid.");

    private static JsonResult Failure(int status, string code, string detail)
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
                422 => "Unprocessable request",
                _ => "Internal error"
            },
            Status = status,
            Detail = detail,
            Instance = "/schedules/manual-drafts"
        };
        problem.Extensions["code"] = code;
        return new JsonResult(problem)
        {
            StatusCode = status,
            ContentType = "application/problem+json"
        };
    }

    private sealed record ManualDraftBody(
        string GroupId,
        string[] Dates,
        HoursBody Hours,
        string? StartingPoint);

    private sealed record HoursBody(string From, string To);
}
