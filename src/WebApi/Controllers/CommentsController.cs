using AITravelPlanner.Application.Auth;
using AITravelPlanner.Application.Me;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;

namespace AITravelPlanner.WebApi.Controllers;

[ApiController]
public sealed class CommentsController(
    IPostComments comments,
    IAuthService auth,
    IAntiforgery antiforgery,
    IConfiguration configuration) : ControllerBase
{
    private const int MaxCommentLength = 1000;

    [HttpGet("/posts/{postId}/comments")]
    [ProducesResponseType(typeof(CommentPageResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        string postId,
        [FromQuery] string? cursor,
        [FromQuery] int limit = 20,
        CancellationToken cancellationToken = default)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await AccountId(cancellationToken);
        if (accountId is null) return Unauthorized();
        if (limit is < 1 or > 50)
            return BadRequest(new ProblemDetails { Title = "Invalid pagination.", Status = StatusCodes.Status400BadRequest });
        if (!Guid.TryParseExact(postId, "N", out var id))
            return NotFound(new ProblemDetails { Title = "Post unavailable.", Status = StatusCodes.Status404NotFound });

        var (page, failureStatus) = await comments.ListAsync(accountId.Value, id, cursor, limit, cancellationToken);
        if (failureStatus != 0)
            return ProblemForStatus(failureStatus);

        return Ok(page);
    }

    [HttpPost("/posts/{postId}/comments")]
    [Consumes("application/json")]
    [RequestSizeLimit(16 * 1024)]
    [ProducesResponseType(typeof(CommentResponse), StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(
        string postId,
        [FromBody] CreateCommentRequest request,
        [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await AccountId(cancellationToken);
        if (accountId is null) return Unauthorized();
        if (!await ValidBrowserMutation(csrfToken))
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Title = "Security validation failed.",
                Status = StatusCodes.Status403Forbidden
            });

        var text = request.Text?.Trim();
        if (string.IsNullOrEmpty(text) || text.EnumerateRunes().Count() > MaxCommentLength)
            return UnprocessableEntity(new ProblemDetails
            {
                Title = "Add text within the allowed length.",
                Status = StatusCodes.Status422UnprocessableEntity
            });

        if (!Guid.TryParseExact(postId, "N", out var id))
            return NotFound(new ProblemDetails { Title = "Post unavailable.", Status = StatusCodes.Status404NotFound });

        var (comment, failureStatus) = await comments.CreateAsync(accountId.Value, id, text, cancellationToken);
        if (failureStatus != 0)
            return ProblemForStatus(failureStatus);

        return Created($"/comments/{comment!.CommentId}", comment);
    }

    [HttpDelete("/comments/{commentId}")]
    public async Task<IActionResult> Delete(
        string commentId,
        [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var accountId = await AccountId(cancellationToken);
        if (accountId is null) return Unauthorized();
        if (!await ValidBrowserMutation(csrfToken))
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Title = "Security validation failed.",
                Status = StatusCodes.Status403Forbidden
            });
        if (!Guid.TryParseExact(commentId, "N", out var id))
            return NotFound(new ProblemDetails { Title = "Comment unavailable.", Status = StatusCodes.Status404NotFound });

        var failureStatus = await comments.DeleteAsync(accountId.Value, id, cancellationToken);
        if (failureStatus != 0)
            return ProblemForStatus(failureStatus);

        return NoContent();
    }

    private ObjectResult ProblemForStatus(int status)
        => StatusCode(status, new ProblemDetails
        {
            Status = status,
            Title = status switch
            {
                StatusCodes.Status400BadRequest => "Invalid cursor or pagination.",
                StatusCodes.Status403Forbidden => "You cannot delete this content.",
                StatusCodes.Status404NotFound => "Post unavailable.",
                StatusCodes.Status422UnprocessableEntity => "Add text within the allowed length.",
                StatusCodes.Status429TooManyRequests => "Please wait before trying again.",
                _ => "The request could not be completed."
            }
        });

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
