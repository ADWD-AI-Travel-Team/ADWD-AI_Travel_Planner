using Application.Abstractions.Messaging;
using AITravelPlanner.Application.Abstractions.Repositories;
using AITravelPlanner.Application.DTOs;
using Domain.Shared;

namespace AITravelPlanner.Application.Place;

public sealed class UpsertPlaceReviewCommandHandler(IPlaceRepository repository)
    : ICommandHandler<UpsertPlaceReviewCommand, ReviewWriteOutcome>
{
    public async Task<Result<ReviewWriteOutcome>> Handle(
        UpsertPlaceReviewCommand request,
        CancellationToken cancellationToken)
    {
        if (request.Rating is null)
            return Result.Failure<ReviewWriteOutcome>(PlaceErrors.Internal);

        var result = await repository.UpsertReviewAsync(
            request.AccountId,
            request.PlaceId,
            (short)request.Rating.Value,
            cancellationToken);

        return result.Status switch
        {
            ReviewWriteStatus.Created when result.Review is not null =>
                Result.Success(new ReviewWriteOutcome(true, result.Review)),
            ReviewWriteStatus.Existing when result.Review is not null =>
                Result.Success(new ReviewWriteOutcome(false, result.Review)),
            ReviewWriteStatus.PlaceNotFound =>
                Result.Failure<ReviewWriteOutcome>(PlaceErrors.NotFound),
            ReviewWriteStatus.CheckInRequired =>
                Result.Failure<ReviewWriteOutcome>(PlaceErrors.Forbidden),
            _ => Result.Failure<ReviewWriteOutcome>(PlaceErrors.Internal)
        };
    }
}
