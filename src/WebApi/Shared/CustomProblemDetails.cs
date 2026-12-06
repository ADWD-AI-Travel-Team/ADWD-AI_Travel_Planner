using Domain.Shared;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace AITravelPlanner.WebApi.Shared;

public sealed class CustomProblemDetails : ProblemDetails
{
    public CustomProblemDetails(
        string title,
        int status,
        Error error,
        ValidationError[]? errors = null)
    {
        Type = Uri.TryCreate(error.Code, UriKind.Absolute, out _)
            ? error.Code
            : "about:blank";
        Title = Type == "about:blank"
            ? status switch
            {
                StatusCodes.Status400BadRequest => "Bad Request",
                StatusCodes.Status422UnprocessableEntity => "Unprocessable Content",
                _ => title
            }
            : title;
        Status = status;
        Detail = error.Message;

        if (errors is { Length: > 0 })
        {
            Extensions[nameof(errors)] = errors
                .Select(validationError => new Dictionary<string, string>
                {
                    ["pointer"] = validationError.Pointer,
                    ["detail"] = validationError.Detail
                })
                .ToArray();
        }
    }
}
