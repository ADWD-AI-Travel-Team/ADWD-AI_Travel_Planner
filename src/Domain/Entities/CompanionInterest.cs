namespace Domain.Entities;

public sealed class CompanionInterest
{
    public Guid SenderAccountId { get; set; }
    public Guid TargetAccountId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public User Sender { get; set; } = null!;
    public User Target { get; set; } = null!;
}
