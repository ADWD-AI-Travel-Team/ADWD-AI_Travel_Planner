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
using AITravelPlanner.WebApi.Middleware;
using AITravelPlanner.WebApi.Shared;
using Domain.Shared;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.DataProtection;
using AITravelPlanner.Application.Mcp;

var builder = WebApplication.CreateBuilder(args);
AITravelPlanner.WebApi.Observability.PlanningObservability.AddPlanningObservability(builder);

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
builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        if (HttpMethods.IsGet(context.HttpContext.Request.Method)
            && (context.HttpContext.Request.Path == "/me/want-to-go"
                || context.HttpContext.Request.Path == "/place/visited-places"))
        {
            var paginationProblem = new ProblemDetails
            {
                Type = "https://ai-travel.example/problems/invalid-pagination",
                Title = "Invalid pagination",
                Status = StatusCodes.Status400BadRequest,
                Detail = "The page or page size is invalid.",
                Instance = context.HttpContext.Request.Path
            };
            return new JsonResult(paginationProblem)
            {
                StatusCode = StatusCodes.Status400BadRequest,
                ContentType = "application/problem+json"
            };
        }

        if (HttpMethods.IsPut(context.HttpContext.Request.Method)
            && context.HttpContext.Request.Path.Value?.StartsWith(
                "/place/reviews/",
                StringComparison.Ordinal) == true
            && context.ModelState.Keys.Any(key =>
                key.EndsWith("rating", StringComparison.OrdinalIgnoreCase)))
        {
            const string ratingError = "Rating must be a whole number from 1 to 5.";
            var ratingValidationError = new Error(
                "https://ai-travel.example/problems/validation",
                ratingError,
                "Invalid request");
            var ratingProblem = new CustomProblemDetails(
                ratingValidationError.Title,
                StatusCodes.Status422UnprocessableEntity,
                ratingValidationError,
                [new ValidationError("/rating", ratingError)])
            {
                Instance = context.HttpContext.Request.Path
            };
            return new JsonResult(ratingProblem)
            {
                StatusCode = StatusCodes.Status422UnprocessableEntity,
                ContentType = "application/problem+json"
            };
        }

        var requestPath = context.HttpContext.Request.Path;
        if (requestPath.StartsWithSegments("/groups")
            || requestPath.StartsWithSegments("/group-invitations")
            || requestPath.StartsWithSegments("/me/active-group"))
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            var groupProblem = new ProblemDetails
            {
                Type = "https://ai-travel.example/problems/validation",
                Title = "Invalid request",
                Status = StatusCodes.Status400BadRequest,
                Detail = "The request body is malformed or contains an invalid field.",
                Instance = requestPath
            };
            groupProblem.Extensions["code"] = "invalid-json";
            return new JsonResult(groupProblem)
            {
                StatusCode = StatusCodes.Status400BadRequest,
                ContentType = "application/problem+json"
            };
        }

        var errors = context.ModelState
            .Where(entry => entry.Value?.Errors.Count > 0)
            .SelectMany(entry => entry.Value!.Errors.Select(_ =>
                new ValidationError(
                    string.IsNullOrEmpty(entry.Key) ? string.Empty : $"/{entry.Key}",
                    "The request body is malformed or contains an invalid field.")))
            .ToArray();
        if (errors.Length == 0)
        {
            errors =
            [
                new ValidationError(
                    string.Empty,
                    "The request body is malformed or contains an invalid field.")
            ];
        }

        var error = new Error(
            "https://ai-travel.example/problems/validation",
            "The request body is malformed or contains an invalid field.",
            "Invalid request");
        var problem = new CustomProblemDetails(
            error.Title,
            StatusCodes.Status400BadRequest,
            error,
            errors)
        {
            Instance = context.HttpContext.Request.Path
        };
        return new JsonResult(problem)
        {
            StatusCode = StatusCodes.Status400BadRequest,
            ContentType = "application/problem+json"
        };
    };
});
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
    options.Cookie.SameSite = builder.Environment.IsDevelopment()
        ? SameSiteMode.Lax
        : AuthCookiePolicy.SameSite;
});

var allowedOrigins = new[]
{
    builder.Configuration["Auth:FrontendOrigin"],
    builder.Configuration["Auth:AdminOrigin"]
}
    .Where(origin => !string.IsNullOrWhiteSpace(origin))
    .Cast<string>()
    .Distinct(StringComparer.Ordinal)
    .ToArray();
if (allowedOrigins.Length > 0)
{
    builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
        .WithOrigins(allowedOrigins)
        .AllowAnyHeader()
        .AllowAnyMethod()
        .AllowCredentials()));
}
builder.Services.AddHealthChecks();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
var dataProtection = builder.Services.AddDataProtection()
    .SetApplicationName("AITravelPlanner");
var keyRingPath = builder.Configuration["DataProtection:KeyRingPath"];
if (!string.IsNullOrWhiteSpace(keyRingPath))
{
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keyRingPath));
}
else if (builder.Environment.IsProduction())
{
    throw new InvalidOperationException(
        "DataProtection:KeyRingPath must point to a durable shared key ring in production.");
}
builder.Services.AddApplicationDependencies();
builder.Services.AddInfrastructureDependencies();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddSingleton<IAuthAttemptLimiter, AuthAttemptLimiter>();
builder.Services.Configure<McpToolOptions>(
    builder.Configuration.GetSection(McpToolOptions.SectionName));
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNameCaseInsensitive = false;
    options.SerializerOptions.AllowDuplicateProperties = false;
    options.SerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
});
builder.Services.AddTransient<ListPlaces>();

var app = builder.Build();

if (args.Length > 0 && args[0] == "--validate-po-dataset")
{
    if (args.Length != 3)
    {
        throw new ArgumentException(
            "Usage: --validate-po-dataset <places.json> <menu_items.json>");
    }

    await PlaceDatasetImporter.ValidateFilesAsync(
        args[1],
        args[2],
        CancellationToken.None);
    Console.WriteLine("The PO place and menu datasets are valid for import.");
    return;
}

if (args.Length > 0 && args[0] == "--import-po-dataset")
{
    if (args.Length != 3)
    {
        throw new ArgumentException(
            "Usage: --import-po-dataset <places.json> <menu_items.json>");
    }

    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<IPlaceDatasetImporter>()
        .ImportAsync(args[1], args[2], CancellationToken.None);
    Console.WriteLine("The PO place and menu datasets were imported successfully.");
    return;
}

// Configure the HTTP request pipeline.
app.UseExceptionHandler();
app.Use(async (context, next) =>
{
    var path = context.Request.Path;
    if (path.StartsWithSegments("/groups")
        || path.StartsWithSegments("/group-invitations")
        || path.StartsWithSegments("/me/active-group"))
    {
        context.Response.Headers.CacheControl = "no-store";
    }

    await next();
});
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

// Render terminates TLS in front of the container, so trust the proxy headers
// before anything that inspects the request scheme (https redirection, antiforgery).
if (!app.Environment.IsDevelopment())
{
    app.UseForwardedHeaders(new ForwardedHeadersOptions
    {
        ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
        KnownIPNetworks = { },
        KnownProxies = { }
    });
}

app.UseHttpsRedirection();
app.UseCors();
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
