using Application.Abstractions.Messaging;
using AITravelPlanner.Application.DTOs;
using FluentValidation;

namespace AITravelPlanner.Application.Place;

public sealed record UpsertPlaceReviewCommand(
    Guid AccountId,
    string PlaceId,
    int? Rating) : ICommand<ReviewWriteOutcome>;

public sealed class UpsertPlaceReviewCommandValidator : AbstractValidator<UpsertPlaceReviewCommand>
{
    public UpsertPlaceReviewCommandValidator()
    {
        RuleFor(command => command.Rating)
            .NotNull()
            .InclusiveBetween(1, 5)
            .WithMessage("Rating must be a whole number from 1 to 5.");
    }
}
