using Domain.Shared;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using AITravelPlanner.WebApi.Shared;

namespace AITravelPlanner.WebApi.Abstractions;

[ApiController]
public abstract class ApiController : ControllerBase
{
    protected readonly ISender _sender;

    protected ApiController(ISender sender)
    {
        _sender = sender;
    }

    protected IActionResult HandleFailure(Result result, int? statusCode = null) =>
        result switch
        {
            { IsSuccess: true } => throw new InvalidOperationException(),
            IValidationResult validationResult =>
                CreateProblemDetails(
                    new CustomProblemDetails(
                        result.Error.Title,
                        statusCode ?? StatusCodes.Status422UnprocessableEntity,
                        result.Error,
                        validationResult.Errors)),
            _ =>
                CreateProblemDetails(
                    new CustomProblemDetails(
                        result.Error.Title,
                        statusCode ?? StatusCodes.Status400BadRequest,
                        result.Error))
        };

    private ObjectResult CreateProblemDetails(CustomProblemDetails problemDetails)
    {
        problemDetails.Instance = ControllerContext?.HttpContext?.Request.Path.Value;
        return new(problemDetails)
        {
            StatusCode = problemDetails.Status,
            ContentTypes = { "application/problem+json" }
        };
    }
}
