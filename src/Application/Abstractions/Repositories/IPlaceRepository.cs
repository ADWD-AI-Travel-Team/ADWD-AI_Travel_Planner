using AITravelPlanner.Application.DTOs;
using Application.Shared;

namespace AITravelPlanner.Application.Abstractions.Repositories;

public interface IPlaceRepository
{
    Task<CheckInWriteResult> CreateCheckInAsync(
        Guid accountId,
        string placeId,
        CancellationToken cancellationToken);

    Task<PagedList<VisitedPlaceDto>> GetVisitedPlacesAsync(
        Guid accountId,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken);

    Task<ReviewWriteResult> UpsertReviewAsync(
        Guid accountId,
        string placeId,
        short rating,
        CancellationToken cancellationToken);
}
