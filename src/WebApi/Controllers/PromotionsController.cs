using AITravelPlanner.Application.Auth;
using AITravelPlanner.Application.Me;
using Domain.Entities;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace AITravelPlanner.WebApi.Controllers;

[ApiController]
public sealed class PromotionsController(
    IPromotions promotions,
    IAuthService auth,
    UserManager<User> users,
    IAntiforgery antiforgery,
    IConfiguration configuration) : ControllerBase
{
    [HttpPost("/business/promotions")]
    [RequestSizeLimit(16 * 1024)]
    [ProducesResponseType(typeof(PromotionResponse), StatusCodes.Status202Accepted)]
    public async Task<IActionResult> Create([FromBody] CreatePromotionRequest request, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await AccountId(cancellationToken);
        if (accountId is null) return Unauthorized();
        var user = await users.FindByIdAsync(accountId.Value.ToString());
        if (user is null || !await users.IsInRoleAsync(user, "business")) return Forbidden("Business role required.");
        if (!await ValidBrowserMutation(csrfToken)) return Forbidden("Invalid CSRF token or origin.");
        var result = await promotions.CreateAsync(accountId.Value, request, cancellationToken);
        if (result.FailureStatus != 0) return StatusCode(result.FailureStatus, new ProblemDetails { Title = result.FailureStatus == 404 ? "This place is unavailable." : result.FailureStatus == 429 ? "Daily promotion limit reached." : "Check the promotion fields or pending limit.", Status = result.FailureStatus });
        return Accepted($"/business/promotions/{result.Promotion!.PromotionId}", result.Promotion);
    }

    [HttpGet("/business/promotions")]
    [ProducesResponseType(typeof(PromotionQueueResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> ListMine([FromQuery] string? status, [FromQuery] int limit = 50, CancellationToken cancellationToken = default)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await AccountId(cancellationToken);
        if (accountId is null) return Unauthorized();
        var user = await users.FindByIdAsync(accountId.Value.ToString());
        if (user is null || !await users.IsInRoleAsync(user, "business")) return Forbidden("Business role required.");
        if (limit is < 1 or > 50) return BadRequest(new ProblemDetails { Title = "Invalid pagination.", Status = 400 });
        if (status is not null && status is not ("pending" or "approved" or "rejected")) return BadRequest(new ProblemDetails { Title = "Invalid status.", Status = 400 });
        return Ok(new PromotionQueueResponse(await promotions.ListMineAsync(accountId.Value, status, limit, cancellationToken), null));
    }

    [HttpGet("/business/promotions/{promotionId}")]
    public async Task<IActionResult> Get(string promotionId, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await AccountId(cancellationToken);
        if (accountId is null || !Guid.TryParseExact(promotionId, "N", out var id)) return accountId is null ? Unauthorized() : NotFound();
        var user = await users.FindByIdAsync(accountId.Value.ToString());
        var response = await promotions.GetAsync(accountId.Value, id, user is not null && await users.IsInRoleAsync(user, "administrator"), cancellationToken);
        return response is null ? NotFound() : Ok(response);
    }

    [HttpGet("/admin/promotions")]
    public async Task<IActionResult> Queue([FromQuery] string? status, [FromQuery] int limit = 20, CancellationToken cancellationToken = default)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await AccountId(cancellationToken);
        if (accountId is null) return Unauthorized();
        var user = await users.FindByIdAsync(accountId.Value.ToString());
        if (user is null || !await users.IsInRoleAsync(user, "administrator")) return Forbidden("Administrator role required.");
        if (limit is < 1 or > 50) return BadRequest(new ProblemDetails { Title = "Invalid pagination.", Status = 400 });
        if (status is not null && status is not ("pending" or "approved" or "rejected")) return BadRequest(new ProblemDetails { Title = "Invalid status.", Status = 400 });
        return Ok(new PromotionQueueResponse(await promotions.ListAsync(status, limit, cancellationToken), null));
    }

    [HttpPut("/admin/promotions/{promotionId}/decision")]
    public async Task<IActionResult> Decide(string promotionId, [FromBody] PromotionDecisionRequest request, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await AccountId(cancellationToken);
        if (accountId is null) return Unauthorized();
        var user = await users.FindByIdAsync(accountId.Value.ToString());
        if (user is null || !await users.IsInRoleAsync(user, "administrator")) return Forbidden("Administrator role required.");
        if (!await ValidBrowserMutation(csrfToken, allowAdminOrigin: true) || !Guid.TryParseExact(promotionId, "N", out var id)) return BadRequest(new ProblemDetails { Title = "Invalid promotion.", Status = 400 });
        var result = await promotions.DecideAsync(accountId.Value, id, request, cancellationToken);
        return result.FailureStatus == 0 ? Ok(result.Promotion) : StatusCode(result.FailureStatus, new ProblemDetails { Title = "The promotion decision could not be applied.", Status = result.FailureStatus });
    }

    [HttpDelete("/business/promotions/{promotionId}")]
    public async Task<IActionResult> Withdraw(string promotionId, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await AccountId(cancellationToken);
        if (accountId is null) return Unauthorized();
        var user = await users.FindByIdAsync(accountId.Value.ToString());
        if (user is null || !await users.IsInRoleAsync(user, "business")) return Forbidden("Business role required.");
        if (!await ValidBrowserMutation(csrfToken) || !Guid.TryParseExact(promotionId, "N", out var id)) return NotFound();
        var status = await promotions.WithdrawAsync(accountId.Value, id, cancellationToken);
        return status == 0 ? NoContent() : NotFound();
    }

    private ObjectResult Forbidden(string title)
        => StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
        {
            Title = title,
            Status = StatusCodes.Status403Forbidden
        });

    private async Task<Guid?> AccountId(CancellationToken cancellationToken)
    {
        Request.Cookies.TryGetValue("session_id", out var sessionId);
        return await auth.GetAccountIdForSessionAsync(sessionId, cancellationToken);
    }

    private async Task<bool> ValidBrowserMutation(string? csrfToken, bool allowAdminOrigin = false)
    {
        if (string.IsNullOrWhiteSpace(csrfToken) || !await antiforgery.IsRequestValidAsync(HttpContext)) return false;
        if (!Request.Headers.TryGetValue("Origin", out var origin)) return true;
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
