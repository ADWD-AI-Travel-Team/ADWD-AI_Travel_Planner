using System.Text.Json;
using AITravelPlanner.WebApi.Abstractions;
using Domain.Shared;
using Microsoft.AspNetCore.Mvc;

namespace AITravelPlanner.ContractTests;

public sealed class ProblemDetailsContractTests
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public void Validation_failure_uses_rfc9457_problem_shape()
    {
        var error = new Error(
            "https://menu.example/problems/unknown-menu-item",
            "1 line names an unknown menu item",
            "Unknown menu item");
        var validationErrors = new[]
        {
            new ValidationError("/items/1/menuItemId", "menu item 99999 does not exist")
        };
        var result = Result.Failure<object>(error, validationErrors);
        var actionResult = new TestApiController().Handle(result);

        var response = Assert.IsType<ObjectResult>(actionResult);
        Assert.Equal(422, response.StatusCode);
        Assert.Contains("application/problem+json", response.ContentTypes);

        using var document = JsonDocument.Parse(JsonSerializer.Serialize(
            response.Value,
            SerializerOptions));
        var body = document.RootElement;
        Assert.Equal("https://menu.example/problems/unknown-menu-item", body.GetProperty("type").GetString());
        Assert.Equal("Unknown menu item", body.GetProperty("title").GetString());
        Assert.Equal(422, body.GetProperty("status").GetInt32());
        Assert.Equal("1 line names an unknown menu item", body.GetProperty("detail").GetString());

        var validationError = body.GetProperty("errors")[0];
        Assert.Equal("/items/1/menuItemId", validationError.GetProperty("pointer").GetString());
        Assert.Equal("menu item 99999 does not exist", validationError.GetProperty("detail").GetString());
    }

    private sealed class TestApiController : ApiController
    {
        public TestApiController()
            : base(null!)
        {
        }

        public IActionResult Handle(Result result) => HandleFailure(result);
    }
}
