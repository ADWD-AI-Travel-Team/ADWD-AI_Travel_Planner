using Domain.Entities;

namespace AITravelPlanner.ContractTests;

public sealed class GroupBudgetReadinessTests
{
    [Fact]
    public void Readiness_requires_members_and_configured_amounts_not_a_sum_of_caps()
    {
        var group = new TravelGroup { TotalBudgetVnd = 0 };
        Assert.False(group.IsBudgetReady());
        group.Memberships.Add(new GroupMembership { CapVnd = 0 });
        Assert.True(group.IsBudgetReady());
        var second = new GroupMembership();
        group.Memberships.Add(second);
        Assert.False(group.IsBudgetReady());
        second.CapVnd = 100;
        Assert.True(group.IsBudgetReady());
        group.TotalBudgetVnd = null;
        Assert.False(group.IsBudgetReady());
    }
}
