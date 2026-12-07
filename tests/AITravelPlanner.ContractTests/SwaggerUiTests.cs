using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AITravelPlanner.ContractTests;

public sealed class SwaggerUiTests
{
    [Fact]
    public async Task Development_exposes_interactive_swagger_ui_and_api_document()
    {
        await using var host = new DevelopmentTestHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });

        var uiResponse = await client.GetAsync("/swagger");
        var ui = await uiResponse.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, uiResponse.StatusCode);
        Assert.Contains("swagger-ui", ui, StringComparison.OrdinalIgnoreCase);

        var documentResponse = await client.GetAsync("/openapi/v1.json");
        var document = await documentResponse.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, documentResponse.StatusCode);
        Assert.Contains("\"/auth/accounts\"", document, StringComparison.Ordinal);
        Assert.Contains("\"/auth/sessions\"", document, StringComparison.Ordinal);
        Assert.Contains("\"/auth/session\"", document, StringComparison.Ordinal);

        using var openApi = System.Text.Json.JsonDocument.Parse(document);
        var paths = openApi.RootElement.GetProperty("paths");
        AssertCsrfHeader(paths.GetProperty("/auth/accounts").GetProperty("post"));
        AssertCsrfHeader(paths.GetProperty("/auth/sessions").GetProperty("post"));
        AssertCsrfHeader(paths.GetProperty("/auth/session").GetProperty("delete"));
        AssertCsrfHeader(paths.GetProperty("/me/profile/interests").GetProperty("put"));
        AssertCsrfHeader(paths.GetProperty("/me/want-to-go").GetProperty("post"));
        AssertCsrfHeader(paths.GetProperty("/me/want-to-go/{placeId}").GetProperty("delete"));
        AssertCsrfHeader(paths.GetProperty("/place/check-ins").GetProperty("post"));
        AssertCsrfHeader(paths.GetProperty("/place/reviews/{placeId}").GetProperty("put"));
        AssertIntegerQueryParameter(
            paths.GetProperty("/me/want-to-go").GetProperty("get"),
            "page");
        AssertIntegerQueryParameter(
            paths.GetProperty("/me/want-to-go").GetProperty("get"),
            "pageSize");
        AssertIntegerQueryParameter(
            paths.GetProperty("/place/visited-places").GetProperty("get"),
            "page");
        AssertIntegerQueryParameter(
            paths.GetProperty("/place/visited-places").GetProperty("get"),
            "pageSize");
    }

    private static void AssertIntegerQueryParameter(
        System.Text.Json.JsonElement operation,
        string name)
    {
        var parameter = operation.GetProperty("parameters")
            .EnumerateArray()
            .Single(candidate =>
                candidate.GetProperty("name").GetString() == name);

        Assert.Equal("query", parameter.GetProperty("in").GetString());

        var type = parameter.GetProperty("schema").GetProperty("type");
        var isInteger = type.ValueKind switch
        {
            System.Text.Json.JsonValueKind.String => type.GetString() == "integer",
            System.Text.Json.JsonValueKind.Array => type.EnumerateArray()
                .Any(item => item.GetString() == "integer"),
            _ => false
        };
        Assert.True(isInteger, $"The '{name}' query parameter must be an integer.");
    }

    private static void AssertCsrfHeader(System.Text.Json.JsonElement operation)
    {
        var hasCsrfHeader = operation.GetProperty("parameters")
            .EnumerateArray()
            .Any(parameter =>
                parameter.GetProperty("name").GetString() == "X-CSRF-TOKEN"
                && parameter.GetProperty("in").GetString() == "header");

        Assert.True(hasCsrfHeader, "The operation must document the X-CSRF-TOKEN header.");
    }

    private sealed class DevelopmentTestHost : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
            => builder.UseEnvironment("Development");
    }
}
