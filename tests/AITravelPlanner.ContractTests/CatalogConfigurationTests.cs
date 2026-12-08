using AITravelPlanner.Application.Places;
using AITravelPlanner.Infrastructure.Places;
using Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace AITravelPlanner.ContractTests;

public sealed class CatalogConfigurationTests
{
    [Fact]
    public void Infrastructure_registers_the_persistent_catalog_and_explicit_importer()
    {
        var services = new ServiceCollection();
        services.AddInfrastructureDependencies();

        var catalog = Assert.Single(
            services,
            descriptor => descriptor.ServiceType == typeof(IPlaceCatalog));
        Assert.Equal(ServiceLifetime.Scoped, catalog.Lifetime);
        Assert.Equal(typeof(EfPlaceCatalog), catalog.ImplementationType);

        var importer = Assert.Single(
            services,
            descriptor => descriptor.ServiceType == typeof(IPlaceDatasetImporter));
        Assert.Equal(ServiceLifetime.Scoped, importer.Lifetime);
        Assert.Equal(typeof(PlaceDatasetImporter), importer.ImplementationType);
    }
}
