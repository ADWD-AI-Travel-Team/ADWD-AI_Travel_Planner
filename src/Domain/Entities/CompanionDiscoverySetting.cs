namespace Domain.Entities;

public sealed class CompanionDiscoverySetting
{
    public Guid AccountId { get; set; }
    public bool OptedIn { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public User Account { get; set; } = null!;
}
