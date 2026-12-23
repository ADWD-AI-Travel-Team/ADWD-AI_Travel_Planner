using AITravelPlanner.Application.Auth;
using AITravelPlanner.Application.Me;
using Domain.Entities;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace AITravelPlanner.WebApi.Controllers;

[ApiController]
public sealed class SafetyController(
    ISafetyService safety,
    IAuthService auth,
    UserManager<User> users,
    IAntiforgery antiforgery,
    IConfiguration configuration) : ControllerBase
{
    [HttpGet("/me/blocks")]
    [ProducesResponseType(typeof(BlockedMembersListResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> ListBlocks(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await AccountId(cancellationToken);
        if (accountId is null) return Unauthorized();
        return Ok(new BlockedMembersListResponse(await safety.ListBlocksAsync(accountId.Value, cancellationToken)));
    }

    [HttpPut("/me/blocks/{memberId}")]
    public async Task<IActionResult> Block(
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
            return ProblemFor(StatusCodes.Status400BadRequest, "This block request is invalid.");

        var status = await safety.BlockMemberAsync(accountId.Value, targetId, cancellationToken);
        return status == 0 ? NoContent() : ProblemFor(status, BlockErrorTitle(status));
    }

    [HttpDelete("/me/blocks/{memberId}")]
    public async Task<IActionResult> Unblock(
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
            return ProblemFor(StatusCodes.Status400BadRequest, "This block request is invalid.");

        var status = await safety.UnblockMemberAsync(accountId.Value, targetId, cancellationToken);
        return status == 0 ? NoContent() : ProblemFor(status, BlockErrorTitle(status));
    }

    [HttpPost("/me/reports")]
    [Consumes("application/json")]
    [RequestSizeLimit(8 * 1024)]
    [ProducesResponseType(typeof(ReportCreatedResponse), StatusCodes.Status202Accepted)]
    public async Task<IActionResult> CreateReport(
        [FromBody] CreateReportRequest request,
        [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await AccountId(cancellationToken);
        if (accountId is null) return Unauthorized();
        if (!await ValidBrowserMutation(csrfToken))
            return ProblemFor(StatusCodes.Status403Forbidden, "Security validation failed.");

        var (created, duplicateId, status) = await safety.CreateReportAsync(accountId.Value, request, cancellationToken);
        if (status == StatusCodes.Status409Conflict)
        {
            return StatusCode(StatusCodes.Status409Conflict, new
            {
                title = "You already reported this item.",
                status = StatusCodes.Status409Conflict,
                reportId = duplicateId
            });
        }
        if (status != 0)
            return ProblemFor(status, status switch
            {
                StatusCodes.Status400BadRequest => "Choose a valid reason and shorten the details.",
                StatusCodes.Status404NotFound => "This member or content is unavailable.",
                StatusCodes.Status429TooManyRequests => "Please wait before trying again.",
                _ => "We could not submit this report."
            });

        return Accepted($"/me/reports/{created!.ReportId}", created);
    }

    [HttpGet("/me/reports/{reportId}")]
    [ProducesResponseType(typeof(MemberReportStatusResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetOwnReport(string reportId, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await AccountId(cancellationToken);
        if (accountId is null) return Unauthorized();
        if (!Guid.TryParseExact(reportId, "N", out var id) && !Guid.TryParse(reportId, out id))
            return NotFound();

        var report = await safety.GetOwnReportAsync(accountId.Value, id, cancellationToken);
        return report is null ? NotFound() : Ok(report);
    }

    [HttpGet("/admin/reports")]
    [ProducesResponseType(typeof(AdminReportQueueResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAdminReports(
        [FromQuery] string? status,
        [FromQuery] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await AccountId(cancellationToken);
        if (accountId is null) return Unauthorized();
        var user = await users.FindByIdAsync(accountId.Value.ToString());
        if (user is null || !await users.IsInRoleAsync(user, "administrator"))
            return ProblemFor(StatusCodes.Status403Forbidden, "Administrator role required.");
        if (limit is < 1 or > 50)
            return ProblemFor(StatusCodes.Status400BadRequest, "Invalid pagination.");
        if (status is not null && status is not ("open" or "resolved"))
            return ProblemFor(StatusCodes.Status400BadRequest, "Invalid status.");

        return Ok(new AdminReportQueueResponse(await safety.ListAdminReportsAsync(status, limit, cancellationToken), null));
    }

    [HttpPut("/admin/reports/{reportId}/resolution")]
    [Consumes("application/json")]
    [ProducesResponseType(typeof(AdminReportResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> ResolveReport(
        string reportId,
        [FromBody] ResolveReportRequest request,
        [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await AccountId(cancellationToken);
        if (accountId is null) return Unauthorized();
        var user = await users.FindByIdAsync(accountId.Value.ToString());
        if (user is null || !await users.IsInRoleAsync(user, "administrator"))
            return ProblemFor(StatusCodes.Status403Forbidden, "Administrator role required.");
        if (!await ValidBrowserMutation(csrfToken, allowAdminOrigin: true))
            return ProblemFor(StatusCodes.Status403Forbidden, "Security validation failed.");
        if (!Guid.TryParseExact(reportId, "N", out var id) && !Guid.TryParse(reportId, out id))
            return ProblemFor(StatusCodes.Status404NotFound, "Report not found.");

        var (report, failureStatus) = await safety.ResolveReportAsync(accountId.Value, id, request, cancellationToken);
        return failureStatus == 0
            ? Ok(report)
            : ProblemFor(failureStatus, failureStatus switch
            {
                StatusCodes.Status400BadRequest => "Provide a valid decision and internal note.",
                StatusCodes.Status404NotFound => "Report not found.",
                StatusCodes.Status409Conflict => "This report was already resolved with a different decision.",
                _ => "Could not resolve this report."
            });
    }

    private ObjectResult ProblemFor(int status, string title)
        => StatusCode(status, new ProblemDetails { Status = status, Title = title });

    private static string BlockErrorTitle(int status) => status switch
    {
        StatusCodes.Status400BadRequest => "This block request is invalid.",
        StatusCodes.Status404NotFound => "This member is unavailable.",
        StatusCodes.Status429TooManyRequests => "Please wait before trying again.",
        _ => "We could not update your block list."
    };

    private Task<Guid?> AccountId(CancellationToken cancellationToken)
    {
        Request.Cookies.TryGetValue("session_id", out var sessionId);
        return auth.GetAccountIdForSessionAsync(sessionId, cancellationToken);
    }

    private async Task<bool> ValidBrowserMutation(string? csrfToken, bool allowAdminOrigin = false)
    {
        if (string.IsNullOrWhiteSpace(csrfToken) || !await antiforgery.IsRequestValidAsync(HttpContext))
            return false;
        if (!Request.Headers.TryGetValue("Origin", out var origin))
            return true;
        var requestOrigin = origin.ToString();
        var frontendOrigin = configuration["Auth:FrontendOrigin"];
        if (!string.IsNullOrWhiteSpace(frontendOrigin)
            && string.Equals(requestOrigin, frontendOrigin, StringComparison.Ordinal))
            return true;
        if (allowAdminOrigin)
        {
            var adminOrigin = configuration["Auth:AdminOrigin"];
            if (!string.IsNullOrWhiteSpace(adminOrigin)
                && string.Equals(requestOrigin, adminOrigin, StringComparison.Ordinal))
                return true;
        }
        return false;
    }
}
