using AITravelPlanner.Application.Auth;
using AITravelPlanner.Application.Me;
using Domain.Entities;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace AITravelPlanner.WebApi.Controllers;

[ApiController]
public sealed class ProblemReportsController(
    IProblemReportService reports,
    IAuthService auth,
    UserManager<User> users,
    IAntiforgery antiforgery,
    IConfiguration configuration) : ControllerBase
{
    [HttpPost("/me/problem-reports")]
    [Consumes("application/json")]
    [ProducesResponseType(typeof(ProblemReportResponse), StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(
        [FromBody] CreateProblemReportRequest request,
        [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await AccountId(cancellationToken);
        if (accountId is null) return Unauthorized();
        if (!await ValidBrowserMutation(csrfToken))
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails { Title = "Security validation failed.", Status = 403 });

        var (report, status) = await reports.CreateAsync(accountId.Value, request, cancellationToken);
        if (status != 0)
        {
            return StatusCode(status, new ProblemDetails
            {
                Status = status,
                Title = status == 404 ? "Planning run not found." : "Invalid problem report."
            });
        }

        return StatusCode(StatusCodes.Status201Created, report);
    }

    [HttpGet("/me/problem-reports")]
    [ProducesResponseType(typeof(ProblemReportListResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> ListMine(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await AccountId(cancellationToken);
        if (accountId is null) return Unauthorized();
        return Ok(new ProblemReportListResponse(await reports.ListMineAsync(accountId.Value, cancellationToken)));
    }

    [HttpGet("/admin/problem-reports")]
    [ProducesResponseType(typeof(ProblemReportListResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAdmin(
        [FromQuery] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await AccountId(cancellationToken);
        if (accountId is null) return Unauthorized();
        var user = await users.FindByIdAsync(accountId.Value.ToString());
        if (user is null || !await users.IsInRoleAsync(user, "administrator"))
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails { Title = "Administrator role required.", Status = 403 });
        if (limit is < 1 or > 50)
            return BadRequest(new ProblemDetails { Title = "Invalid pagination.", Status = 400 });

        return Ok(new ProblemReportListResponse(await reports.ListAllAsync(limit, cancellationToken)));
    }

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
