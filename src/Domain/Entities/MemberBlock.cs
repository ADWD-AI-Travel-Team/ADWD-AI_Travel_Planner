namespace Domain.Entities;

public sealed class MemberBlock
{
    public Guid BlockerAccountId { get; set; }
    public Guid BlockedAccountId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public User Blocker { get; set; } = null!;
    public User Blocked { get; set; } = null!;
}
