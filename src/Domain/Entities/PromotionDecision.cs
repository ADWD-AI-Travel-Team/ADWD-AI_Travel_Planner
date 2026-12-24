namespace Domain.Entities;

public sealed class PromotionDecision
{
    public Guid PostId { get; set; }
    public Guid AdminAccountId { get; set; }
    public string Decision { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public DateTimeOffset DecidedAt { get; set; }
    public Post? Post { get; set; }
}
