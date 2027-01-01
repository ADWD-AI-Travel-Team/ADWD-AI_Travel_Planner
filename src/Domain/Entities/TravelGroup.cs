namespace Domain.Entities;

public sealed class TravelGroup
{
    public Guid GroupId { get; init; } = Guid.NewGuid();
    public Guid CreatorAccountId { get; init; }
    public string Name { get; set; } = string.Empty;
    public long? TotalBudgetVnd { get; set; }
    public long Revision { get; set; } = 1;
    public long Graph1MembershipRevision { get; private set; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public Guid? PinnedScheduleId { get; set; }
    public Guid? PinnedByAccountId { get; set; }
    public DateTimeOffset? PinnedAt { get; set; }

    public ICollection<GroupMembership> Memberships { get; set; } = [];
    public ICollection<GroupInvitation> Invitations { get; set; } = [];

    // Evaluate only on a group loaded with its complete membership.
    public bool IsBudgetReady()
        => TotalBudgetVnd is not null
            && Memberships.Count > 0
            && Memberships.All(member => member.CapVnd is not null);
}
