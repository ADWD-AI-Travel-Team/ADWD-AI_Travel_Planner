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
