using AITravelPlanner.Application.Auth;
using AITravelPlanner.Application.Me;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;

namespace AITravelPlanner.WebApi.Controllers;

[ApiController]
public sealed class CompanionsController(
    ICompanionService companions,
    IAuthService auth,
    IAntiforgery antiforgery,
    IConfiguration configuration) : ControllerBase
{
    [HttpGet("/me/companion-discovery")]
    [ProducesResponseType(typeof(CompanionDiscoverySettingResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSetting(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await AccountId(cancellationToken);
        if (accountId is null) return Unauthorized();
        return Ok(await companions.GetDiscoverySettingAsync(accountId.Value, cancellationToken));
    }

    [HttpPut("/me/companion-discovery")]
    [Consumes("application/json")]
    [ProducesResponseType(typeof(CompanionDiscoverySettingResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateSetting(
        [FromBody] UpdateCompanionDiscoveryRequest request,
        [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await AccountId(cancellationToken);
        if (accountId is null) return Unauthorized();
        if (!await ValidBrowserMutation(csrfToken))
            return ProblemFor(StatusCodes.Status403Forbidden, "Security validation failed.");
        if (request.OptedIn is null)
            return ProblemFor(StatusCodes.Status400BadRequest, "Choose whether to opt in or out.");

        return Ok(await companions.SetDiscoverySettingAsync(accountId.Value, request.OptedIn.Value, cancellationToken));
    }

    [HttpGet("/me/companions")]
    [ProducesResponseType(typeof(CompanionDiscoveryResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Discover(
        [FromQuery] int limit = 20,
        CancellationToken cancellationToken = default)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await AccountId(cancellationToken);
        if (accountId is null) return Unauthorized();

        var (response, failureStatus) = await companions.DiscoverAsync(accountId.Value, limit, cancellationToken);
        if (failureStatus != 0)
            return ProblemFor(failureStatus, failureStatus switch
            {
                StatusCodes.Status400BadRequest => "Invalid query.",
                StatusCodes.Status409Conflict => "Opt in before viewing companion suggestions.",
                StatusCodes.Status429TooManyRequests => "Please wait before trying again.",
                StatusCodes.Status503ServiceUnavailable => "Companion suggestions are temporarily unavailable.",
                _ => "Could not load companion suggestions."
            });

        return Ok(response);
    }

    [HttpPost("/me/companions/{memberId}/interest")]
    [ProducesResponseType(typeof(CompanionInterestResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> ExpressInterest(
        string memberId,
        [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await AccountId(cancellationToken);
        if (accountId is null) return Unauthorized();
        if (!await ValidBrowserMutation(csrfToken))
            return ProblemFor(StatusCodes.Status403Forbidden, "Security validation failed.");
        if (!Guid.TryParseExact(memberId, "N", out var targetId) && !Guid.TryParse(memberId, out targetId))
            return ProblemFor(StatusCodes.Status400BadRequest, "Invalid member ID.");

        var (response, failureStatus) = await companions.ExpressInterestAsync(accountId.Value, targetId, cancellationToken);
        return failureStatus == 0
            ? Ok(response)
            : ProblemFor(failureStatus, failureStatus switch
            {
                StatusCodes.Status400BadRequest => "Invalid member ID.",
                StatusCodes.Status404NotFound => "This companion is unavailable.",
                StatusCodes.Status409Conflict => "Opt in before connecting with companions.",
                _ => "Could not send interest."
            });
    }

    [HttpDelete("/me/companions/{memberId}/interest")]
    public async Task<IActionResult> WithdrawInterest(
        string memberId,
        [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await AccountId(cancellationToken);
        if (accountId is null) return Unauthorized();
        if (!await ValidBrowserMutation(csrfToken))
            return ProblemFor(StatusCodes.Status403Forbidden, "Security validation failed.");
        if (!Guid.TryParseExact(memberId, "N", out var targetId) && !Guid.TryParse(memberId, out targetId))
            return ProblemFor(StatusCodes.Status400BadRequest, "Invalid member ID.");

        var failureStatus = await companions.WithdrawInterestAsync(accountId.Value, targetId, cancellationToken);
        return failureStatus == 0 ? NoContent() : ProblemFor(failureStatus, "Invalid member ID.");
    }

    [HttpGet("/me/companions/matches")]
    [ProducesResponseType(typeof(CompanionMatchesResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Matches(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await AccountId(cancellationToken);
        if (accountId is null) return Unauthorized();

        var (response, failureStatus) = await companions.ListMatchesAsync(accountId.Value, cancellationToken);
        return failureStatus == 0
            ? Ok(response)
            : ProblemFor(failureStatus, "Opt in before viewing your matches.");
    }

    [HttpPost("/me/companions/{memberId}/group-invitations")]
    [Consumes("application/json")]
    [ProducesResponseType(typeof(CompanionGroupInviteItemResponse), StatusCodes.Status201Created)]
    public async Task<IActionResult> SendGroupInvitation(
        string memberId,
        [FromBody] SendCompanionGroupInviteRequest request,
        [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKeyHeader,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        Request.Cookies.TryGetValue("session_id", out var sessionToken);
        var accountId = await auth.GetAccountIdForSessionAsync(sessionToken, cancellationToken);
        if (accountId is null || !Guid.TryParseExact(sessionToken, "N", out var sessionId))
            return Unauthorized();
        if (!await ValidBrowserMutation(csrfToken))
            return ProblemFor(StatusCodes.Status403Forbidden, "Security validation failed.");
        if (!Guid.TryParseExact(memberId, "N", out var targetId) && !Guid.TryParse(memberId, out targetId))
            return ProblemFor(StatusCodes.Status400BadRequest, "Invalid member ID.");
        if (!Guid.TryParse(request.GroupId, out var groupId))
            return ProblemFor(StatusCodes.Status400BadRequest, "Choose a valid travel group.");

        var idempotencyKey = Guid.TryParse(idempotencyKeyHeader, out var parsedKey)
            ? parsedKey
            : Guid.NewGuid();

        var (invite, failureStatus, errorDetail) = await companions.SendGroupInvitationAsync(
            accountId.Value,
            sessionId,
            targetId,
            groupId,
            idempotencyKey,
            cancellationToken);

        return failureStatus == 0
            ? StatusCode(StatusCodes.Status201Created, invite)
            : ProblemFor(failureStatus, errorDetail ?? "Could not send group invitation.");
    }

    private ObjectResult ProblemFor(int status, string title)
        => StatusCode(status, new ProblemDetails { Status = status, Title = title });

    private Task<Guid?> AccountId(CancellationToken cancellationToken)
    {
        Request.Cookies.TryGetValue("session_id", out var sessionId);
        return auth.GetAccountIdForSessionAsync(sessionId, cancellationToken);
    }

    private async Task<bool> ValidBrowserMutation(string? csrfToken)
    {
        if (string.IsNullOrWhiteSpace(csrfToken) || !await antiforgery.IsRequestValidAsync(HttpContext))
            return false;
        return !Request.Headers.TryGetValue("Origin", out var origin)
            || string.Equals(origin.ToString(), configuration["Auth:FrontendOrigin"], StringComparison.Ordinal);
    }
}
