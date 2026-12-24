namespace Domain.Entities;

public sealed class CompanionGroupInvitation
{
    public Guid InviteId { get; set; }
    public Guid SenderAccountId { get; set; }
    public Guid TargetAccountId { get; set; }
    public Guid GroupId { get; set; }
    public string GroupName { get; set; } = string.Empty;
    public string InvitationUrl { get; set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public User Sender { get; set; } = null!;
    public User Target { get; set; } = null!;
    public TravelGroup Group { get; set; } = null!;
}
