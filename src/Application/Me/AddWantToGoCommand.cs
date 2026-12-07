using Application.Abstractions.Messaging;
using AITravelPlanner.Application.DTOs;
using AITravelPlanner.Application.Place;
using FluentValidation;

namespace AITravelPlanner.Application.Me;

public sealed record AddWantToGoCommand(Guid AccountId, string PlaceId)
    : ICommand<WantToGoEntryDto>;

public sealed class AddWantToGoCommandValidator : AbstractValidator<AddWantToGoCommand>
{
    public AddWantToGoCommandValidator()
    {
        RuleFor(command => command.PlaceId)
            .Must(PlaceIdRules.IsValid)
            .WithMessage("Place ID is malformed.");
    }
}
