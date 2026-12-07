using Application.Abstractions.Messaging;
using AITravelPlanner.Application.Abstractions.Repositories;
using AITravelPlanner.Application.DTOs;
using Application.Shared;
using Domain.Shared;

namespace AITravelPlanner.Application.Place;

public sealed class GetVisitedPlacesQueryHandler(IPlaceRepository repository)
    : IQueryHandler<GetVisitedPlacesQuery, PagedList<VisitedPlaceDto>>
{
    public async Task<Result<PagedList<VisitedPlaceDto>>> Handle(
        GetVisitedPlacesQuery request,
        CancellationToken cancellationToken)
    {
        if (request.PageNumber < 1 || request.PageSize is < 1 or > 50)
            return Result.Failure<PagedList<VisitedPlaceDto>>(PlaceErrors.InvalidPagination);

        var page = await repository.GetVisitedPlacesAsync(
            request.AccountId,
            request.PageNumber,
            request.PageSize,
            cancellationToken);
        return Result.Success(page);
    }
}
