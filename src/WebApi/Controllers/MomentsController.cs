using AITravelPlanner.Application.Me;
using AITravelPlanner.Application.Auth;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;

namespace AITravelPlanner.WebApi.Controllers;

[ApiController]
public sealed class MomentsController(
    IMomentPosts moments,
    IAuthService auth,
    IAntiforgery antiforgery,
    IConfiguration configuration) : ControllerBase
{
    [HttpGet("/feed")]
    [ProducesResponseType(typeof(MomentFeedResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Feed(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await AccountId(cancellationToken);
        if (accountId is null) return Unauthorized();
        return Ok(new MomentFeedResponse(await moments.ListAsync(accountId.Value, cancellationToken)));
    }

    [HttpPost("/me/moments")]
    [Consumes("application/json")]
    [RequestSizeLimit(16 * 1024)]
    [ProducesResponseType(typeof(MomentResponse), StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(
        [FromBody] CreateMomentRequest request,
        [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await AccountId(cancellationToken);
        if (accountId is null) return Unauthorized();
        if (string.IsNullOrWhiteSpace(csrfToken) || !await antiforgery.IsRequestValidAsync(HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden);
        if (Request.Headers.TryGetValue("Origin", out var origin)
            && !string.Equals(origin.ToString(), configuration["Auth:FrontendOrigin"], StringComparison.Ordinal))
            return StatusCode(StatusCodes.Status403Forbidden);

        var text = request.Text?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > 2000)
            return UnprocessableEntity(new ProblemDetails { Title = "Add text within the allowed length.", Status = 422 });
        var result = await moments.CreateAsync(accountId.Value, text, request.PlaceId, cancellationToken);
        if (result.PlaceUnavailable) return NotFound(new ProblemDetails { Title = "This place is unavailable.", Status = 404 });
        return Created($"/posts/{result.Post!.PostId}", result.Post);
    }

    private Task<Guid?> AccountId(CancellationToken cancellationToken)
    {
        Request.Cookies.TryGetValue("session_id", out var sessionId);
        return auth.GetAccountIdForSessionAsync(sessionId, cancellationToken);
    }
}
