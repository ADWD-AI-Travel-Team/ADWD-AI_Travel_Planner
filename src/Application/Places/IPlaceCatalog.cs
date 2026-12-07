using CatalogPlace = AITravelPlanner.Domain.Places.Place;

namespace AITravelPlanner.Application.Places;

public interface IPlaceCatalog
{
    ValueTask<IReadOnlyList<CatalogPlace>> ReadAsync(CancellationToken cancellationToken);
}
