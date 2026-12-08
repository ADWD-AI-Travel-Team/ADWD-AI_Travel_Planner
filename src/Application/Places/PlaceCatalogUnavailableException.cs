namespace AITravelPlanner.Application.Places;

public sealed class PlaceCatalogUnavailableException(
    string message,
    Exception? innerException = null)
    : Exception(message, innerException);
