using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace AITravelPlanner.WebApi.Middleware;

public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException
            && httpContext.RequestAborted.IsCancellationRequested)
        {
            return false;
        }

        logger.LogError(exception, "Unhandled API request failure.");
        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
        httpContext.Response.ContentType = "application/problem+json";
        httpContext.Response.Headers.CacheControl = "no-store";
        var problem = new ProblemDetails
        {
            Type = httpContext.Request.Path.StartsWithSegments("/agent/runs")
                ? "https://ai-travel.example/problems/internal-error"
                : "https://ai-travel.example/problems/internal",
            Title = "Internal error",
            Status = StatusCodes.Status500InternalServerError,
            Detail = "An unexpected error occurred.",
            Instance = httpContext.Request.Path
        };
        problem.Extensions["code"] = "internal-error";
        await httpContext.Response.WriteAsync(
            JsonSerializer.Serialize(problem, JsonSerializerOptions.Web),
            cancellationToken);
        return true;
    }
}
