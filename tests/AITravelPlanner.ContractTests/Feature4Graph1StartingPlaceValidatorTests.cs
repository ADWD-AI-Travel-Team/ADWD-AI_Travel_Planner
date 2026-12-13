using AITravelPlanner.Application.Mcp;
using AITravelPlanner.Infrastructure.Graph1;
using AITravelPlanner.Infrastructure.Places;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;

namespace AITravelPlanner.ContractTests;

public sealed class Feature4Graph1StartingPlaceValidatorTests(Graph1PostgresFixture fixture)
    : IClassFixture<Graph1PostgresFixture>
{
    [Fact]
    public async Task Starting_place_matches_catalog_or_matrix_without_normalization()
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, """{"place_ids":["matrix-only"],"minutes":[[0]]}""");
            await using var dbContext = fixture.CreateDbContext();
            var validator = new Graph1StartingPlaceValidator(dbContext, CreateMatrixReader(path));

            Assert.True((await validator.ValidateAsync("p001", CancellationToken.None)).IsSuccess);
            Assert.True((await validator.ValidateAsync("matrix-only", CancellationToken.None)).IsSuccess);
            foreach (var unknown in new[] { " p001 ", "P001", " matrix-only ", "unknown" })
            {
                var result = await validator.ValidateAsync(unknown, CancellationToken.None);
                Assert.True(result.IsFailure);
                Assert.Equal("https://ai-travel.example/problems/starting-place-not-found", result.Error.Code);
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Unavailable_matrix_is_not_mistaken_for_an_unknown_place()
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, """{"place_ids":["matrix-only"],"minutes":[[]]}""");
            await using var dbContext = fixture.CreateDbContext();
            var validator = new Graph1StartingPlaceValidator(dbContext, CreateMatrixReader(path));

            Assert.True((await validator.ValidateAsync("p001", CancellationToken.None)).IsSuccess);
            await Assert.ThrowsAsync<TravelMatrixUnavailableException>(() =>
                validator.ValidateAsync("unknown", CancellationToken.None));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static TravelMatrixReader CreateMatrixReader(string path)
        => new(Options.Create(new McpToolOptions { TravelTimeMatrixPath = path }), new TestEnvironment());

    private sealed class TestEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "Graph1Tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = string.Empty;
        public string EnvironmentName { get; set; } = "Testing";
        public string ContentRootPath { get; set; } = string.Empty;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
