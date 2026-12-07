using Application.Abstractions.Messaging;
using AITravelPlanner.Application.DTOs;
using Application.Shared;
using FluentValidation;

namespace AITravelPlanner.Application.Place;

public sealed record GetVisitedPlacesQuery(
    Guid AccountId,
    int PageNumber,
    int PageSize) : IQuery<PagedList<VisitedPlaceDto>>;

public sealed class GetVisitedPlacesQueryValidator : AbstractValidator<GetVisitedPlacesQuery>
{
    public GetVisitedPlacesQueryValidator()
    {
        RuleFor(query => query.PageNumber)
            .GreaterThanOrEqualTo(1)
            .WithMessage("Page must be greater than or equal to 1.");

        RuleFor(query => query.PageSize)
            .InclusiveBetween(1, 50)
            .WithMessage("Page size must be between 1 and 50.");
    }
}
