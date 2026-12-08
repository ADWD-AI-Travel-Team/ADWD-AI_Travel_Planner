using AITravelPlanner.Application.Places;
using AITravelPlanner.Domain.Places;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AITravelPlanner.ContractTests;

internal sealed class FakeCatalog : IPlaceCatalog
{
    public IReadOnlyList<PlaceCatalogRecord> Places { get; set; } = [];
    public int Reads { get; private set; }
    public bool ThrowOnRead { get; init; }
    public bool ThrowUnexpectedOnRead { get; init; }

    public ValueTask<IReadOnlyList<PlaceCatalogRecord>> ReadAsync(
        CancellationToken cancellationToken)
    {
        Reads++;
        if (ThrowOnRead)
        {
            return ValueTask.FromException<IReadOnlyList<PlaceCatalogRecord>>(
                new PlaceCatalogUnavailableException(
                    "SECRET_SENTINEL database connection failure"));
        }

        if (ThrowUnexpectedOnRead)
        {
            return ValueTask.FromException<IReadOnlyList<PlaceCatalogRecord>>(
                new InvalidOperationException("SECRET_SENTINEL unexpected catalog failure"));
        }

        return ValueTask.FromResult<IReadOnlyList<PlaceCatalogRecord>>(Places.ToArray());
    }
}

internal sealed class PlacesTestHost(FakeCatalog catalog) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IPlaceCatalog>();
            services.AddSingleton<IPlaceCatalog>(catalog);
        });
    }

    public HttpClient CreateHttpsClient() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false
    });
}

internal static class ReferenceFixture
{
    private static readonly IReadOnlyDictionary<DayOfWeek, IReadOnlyList<OpeningPeriod>> WeekdayHours
        = Enum.GetValues<DayOfWeek>().ToDictionary(
            day => day,
            _ => (IReadOnlyList<OpeningPeriod>)[new OpeningPeriod(9 * 60, 17 * 60)]);

    public static PlaceCatalogRecord Valid(
        int id = 1,
        string name = "Fixture Cafe One",
        string category = "cafe",
        string district = "Quận 1")
    {
        var sourceId = $"p{id:000}";
        return new PlaceCatalogRecord(
            sourceId,
            name,
            null,
            category,
            CategoryLabel(category),
            district,
            "Synthetic address",
            "Synthetic public description",
            10.77m,
            106.69m,
            "poi",
            2,
            60000,
            "indoor",
            60,
            CatalogDataState.Valid,
            new WeeklyOpeningHours(WeekdayHours),
            null,
            CatalogDataState.Valid,
            [new CatalogMenuItem($"{sourceId}-m1", "Fixture ticket", "ticket", 60000)],
            [],
            ["culture"],
            [new CatalogSource("https://example.test/source", ["hours", "menu"])],
            "published",
            true,
            false,
            false);
    }

    public static PlaceCatalogRecord[] Create() =>
    [
        Valid(6, "Fixture Cafe Six"),
        Valid(4, "Fixture Cafe Four", "cafe", "Quận 3"),
        Valid(2, "Fixture Museum Two", "museum"),
        Valid(1),
        Valid(5, "Fixture Museum Five", "museum", "Quận 3"),
        Valid(3, "Fixture Landmark Three", "landmark"),
        Valid(7, "Fixture Unpublished Seven") with { PublicationState = "unpublished" },
        Valid(8, "Fixture Inactive Eight") with { PublicationState = "inactive" },
        Valid(9, "Fixture Deleted Nine") with { IsDeleted = true },
        Valid(10, "Fixture Private Ten") with { PublicationState = "private" },
        Valid(11, "Fixture Draft Eleven") with { PublicationState = "draft" },
        Valid(12, "Fixture Outside City Twelve") with { IsHcmc = false }
    ];

    public static WeeklyOpeningHours Hours(params (DayOfWeek Day, int OpensAt, int ClosesAt)[] periods)
    {
        var days = Enum.GetValues<DayOfWeek>()
            .ToDictionary(
                day => day,
                _ => (IReadOnlyList<OpeningPeriod>)Array.Empty<OpeningPeriod>());
        foreach (var group in periods.GroupBy(period => period.Day))
        {
            days[group.Key] = group
                .Select(period => new OpeningPeriod(period.OpensAt, period.ClosesAt))
                .ToArray();
        }

        return new WeeklyOpeningHours(days);
    }

    private static string CategoryLabel(string category)
        => category switch
        {
            "cafe" => "Cà phê & trà",
            "museum" => "Bảo tàng",
            "landmark" => "Địa danh & công trình",
            _ => category
        };
}
