using Domain.Common;

namespace Domain.Entities;

public class Session : BaseEntity
{
    public Guid AccountId { get; set; }
    public byte[] TokenHash { get; set; } = Array.Empty<byte>();
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public Guid? ActiveGroupId { get; set; }

    public User User { get; set; } = null!;
}
