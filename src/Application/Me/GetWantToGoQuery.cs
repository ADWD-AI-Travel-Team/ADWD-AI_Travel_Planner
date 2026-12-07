using Application.Abstractions.Messaging;
using Application.Shared;
using AITravelPlanner.Application.DTOs;
using FluentValidation;

namespace AITravelPlanner.Application.Me;

public sealed record GetWantToGoQuery(
    Guid AccountId,
    int PageNumber,
    int PageSize) : IQuery<PagedList<WantToGoEntryDto>>;

public sealed class GetWantToGoQueryValidator : AbstractValidator<GetWantToGoQuery>
{
    public GetWantToGoQueryValidator()
    {
        RuleFor(query => query.PageNumber)
            .GreaterThanOrEqualTo(1)
            .WithMessage("Page number must be at least 1.");

        RuleFor(query => query.PageSize)
            .InclusiveBetween(1, 50)
            .WithMessage("Page size must be between 1 and 50.");
    }
}
