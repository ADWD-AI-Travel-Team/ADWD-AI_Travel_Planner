namespace Domain.Entities;

public sealed class GroupMembership
{
    public Guid GroupId { get; init; }
    public Guid AccountId { get; init; }
    public long? CapVnd { get; set; }
    public DateTimeOffset JoinedAt { get; init; } = DateTimeOffset.UtcNow;

    public TravelGroup Group { get; set; } = null!;
    public User User { get; set; } = null!;
}
