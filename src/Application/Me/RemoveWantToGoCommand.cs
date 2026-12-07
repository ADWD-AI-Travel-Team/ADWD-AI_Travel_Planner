using Application.Abstractions.Messaging;
using AITravelPlanner.Application.Place;
using FluentValidation;

namespace AITravelPlanner.Application.Me;

public sealed record RemoveWantToGoCommand(Guid AccountId, string PlaceId) : ICommand;

public sealed class RemoveWantToGoCommandValidator : AbstractValidator<RemoveWantToGoCommand>
{
    public RemoveWantToGoCommandValidator()
    {
        RuleFor(command => command.PlaceId)
            .Must(PlaceIdRules.IsValid)
            .WithMessage("Place ID is malformed.");
    }
}
