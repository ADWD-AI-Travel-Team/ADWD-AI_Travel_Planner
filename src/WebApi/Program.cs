using AITravelPlanner.Application;
using AITravelPlanner.Application.Places;
using AITravelPlanner.Application.Auth;
using Infrastructure;
using Infrastructure.Auth;
using AITravelPlanner.Infrastructure.Places;
using AITravelPlanner.WebApi.Places;
using Microsoft.AspNetCore.Http.Json;
using System.Text.Json.Serialization;
using AITravelPlanner.WebApi.Auth;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNameCaseInsensitive = false;
        options.JsonSerializerOptions.AllowDuplicateProperties = false;
        options.JsonSerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
    });
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
});
builder.Services.AddHealthChecks();
builder.Services.AddApplicationDependencies();
builder.Services.AddInfrastructureDependencies();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddSingleton<IAuthAttemptLimiter, AuthAttemptLimiter>();
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNameCaseInsensitive = false;
    options.SerializerOptions.AllowDuplicateProperties = false;
    options.SerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
});
builder.Services.AddTransient<ListPlaces>();
if (builder.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("Catalog:UsePa2Fixture"))
{
    builder.Services.AddSingleton<IPlaceCatalog, Pa2FixturePlaceCatalog>();
}
else
{
    builder.Services.AddSingleton<IPlaceCatalog, EmptyPlaceCatalog>();
}

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUi(settings =>
    {
        settings.Path = "/swagger";
        settings.DocumentPath = "/openapi/v1.json";
        settings.DocumentTitle = "AI Travel Planner API";
        settings.EnableTryItOut = true;
    });
}

app.UseHttpsRedirection();
app.MapPlaces();
app.MapControllers();
app.MapHealthChecks("/health");

var summaries = new[]
{
    "Freezing", "Bracing", "Chilly", "Cool", "Mild", "Warm", "Balmy", "Hot", "Sweltering", "Scorching"
};

app.MapGet("/weatherforecast", () =>
{
    var forecast = Enumerable.Range(1, 5).Select(index =>
        new WeatherForecast
        (
            DateOnly.FromDateTime(DateTime.Now.AddDays(index)),
            Random.Shared.Next(-20, 55),
            summaries[Random.Shared.Next(summaries.Length)]
        ))
        .ToArray();
    return forecast;
})
.WithName("GetWeatherForecast");

app.Run();

record WeatherForecast(DateOnly Date, int TemperatureC, string? Summary)
{
    public int TemperatureF => 32 + (int)(TemperatureC / 0.5556);
}
