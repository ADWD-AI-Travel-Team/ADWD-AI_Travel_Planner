using Domain.Entities;
using Domain.Shared;

namespace AITravelPlanner.Application.Graph1;

public static class Graph1GroupValidator
{
    private static readonly Error MembershipRequired = new(
        "https://ai-travel.example/problems/group-membership-required",
        "An active group membership is required.",
        "Forbidden");
    private static readonly Error BudgetNotConfigured = new(
        "https://ai-travel.example/problems/budget-not-configured",
        "The group total and every member's cap must be configured.",
        "Budget not configured");

    public static Result Validate(Guid accountId, TravelGroup? trustedGroup)
    {
        if (trustedGroup is null
            || !trustedGroup.Memberships.Any(member => member.AccountId == accountId))
        {
            return Result.Failure(MembershipRequired);
        }

        if (trustedGroup.TotalBudgetVnd is null
            || trustedGroup.Memberships.Any(member => member.CapVnd is null))
        {
            return Result.Failure(BudgetNotConfigured);
        }

        return Result.Success();
    }
}
