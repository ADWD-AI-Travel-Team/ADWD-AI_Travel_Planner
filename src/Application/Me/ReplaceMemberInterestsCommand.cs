using System.Text;
using Application.Abstractions.Messaging;
using AITravelPlanner.Application.DTOs;
using FluentValidation;

namespace AITravelPlanner.Application.Me;

public sealed record ReplaceMemberInterestsCommand(
    Guid AccountId,
    IReadOnlyList<string?>? Interests) : ICommand<MemberProfileDto>;

public sealed class ReplaceMemberInterestsCommandValidator
    : AbstractValidator<ReplaceMemberInterestsCommand>
{
    public ReplaceMemberInterestsCommandValidator()
    {
        RuleFor(command => command.Interests)
            .NotNull()
            .WithMessage("Interests are required.")
            .Must(interests => interests is null || interests.Count <= 20)
            .WithMessage("At most 20 interests are allowed.");

        RuleForEach(command => command.Interests!)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .WithMessage("Each interest is required.")
            .Must(interest =>
                interest is not null
                && CountRunes(interest.Trim()) is >= 1 and <= 64)
            .WithMessage("Each interest must contain 1 to 64 characters after trimming.");

        RuleFor(command => command.Interests)
            .Must(HaveUniqueNormalizedValues)
            .WithMessage("Interests must not contain duplicate values.");
    }

    private static bool HaveUniqueNormalizedValues(IReadOnlyList<string?>? interests)
    {
        if (interests is null)
            return true;

        var normalized = interests
            .Where(interest => interest is not null)
            .Select(interest => interest!.Trim().ToLowerInvariant());
        return normalized.Distinct(StringComparer.Ordinal).Count() == normalized.Count();
    }

    private static int CountRunes(string value) => value.EnumerateRunes().Count();
}
