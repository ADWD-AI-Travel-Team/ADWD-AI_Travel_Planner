using Application.Abstractions.Messaging;
using AITravelPlanner.Application.DTOs;
using FluentValidation;

namespace AITravelPlanner.Application.Place;

public sealed record CreateCheckInCommand(Guid AccountId, string PlaceId)
    : ICommand<CheckInWriteOutcome>;

public sealed class CreateCheckInCommandValidator : AbstractValidator<CreateCheckInCommand>
{
    public CreateCheckInCommandValidator()
    {
        RuleFor(command => command.PlaceId)
            .Must(PlaceIdRules.IsValid)
            .WithMessage("Place ID is malformed.");
    }
}
