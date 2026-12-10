namespace Domain.Entities;

public sealed class GroupInvitation
{
    public Guid InvitationId { get; init; } = Guid.NewGuid();
    public Guid GroupId { get; init; }
    public byte[] TokenHash { get; init; } = [];
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? RevokedAt { get; set; }

    public TravelGroup Group { get; set; } = null!;
}
