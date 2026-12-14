using AITravelPlanner.Application.Graph1;
using AITravelPlanner.Infrastructure.Places;
using Domain.Shared;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AITravelPlanner.Infrastructure.Graph1;

public sealed class Graph1StartingPlaceValidator(
    AppDbContext dbContext,
    TravelMatrixReader matrixReader) : IGraph1StartingPlaceValidator
{
    private static readonly Error StartingPlaceNotFound = new(
        "https://ai-travel.example/problems/starting-place-not-found",
        "The requested starting place is unknown.",
        "Starting place not found");

    public async Task<Result> ValidateAsync(string startingPlaceId, CancellationToken cancellationToken)
    {
        var catalogContainsPlace = await dbContext.Places.AsNoTracking()
            .AnyAsync(place => place.DeletedAt == null && place.SourcePlaceId == startingPlaceId, cancellationToken);
        if (catalogContainsPlace)
            return Result.Success();

        var matrix = await matrixReader.ReadAsync(cancellationToken);
        return matrix.PlaceIndexes.ContainsKey(startingPlaceId)
            ? Result.Success()
            : Result.Failure(StartingPlaceNotFound);
    }
}
