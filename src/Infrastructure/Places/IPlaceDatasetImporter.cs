namespace AITravelPlanner.Infrastructure.Places;

public interface IPlaceDatasetImporter
{
    Task ImportAsync(
        string placesFilePath,
        string menuItemsFilePath,
        CancellationToken cancellationToken);
}
