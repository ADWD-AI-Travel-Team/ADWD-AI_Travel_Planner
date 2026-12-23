namespace Domain.Entities;

public sealed class ReportResolution
{
    public Guid ReportId { get; set; }
    public Guid AdminAccountId { get; set; }
    public string Decision { get; set; } = string.Empty;
    public string InternalNote { get; set; } = string.Empty;
    public DateTimeOffset ResolvedAt { get; set; }
    public MemberReport Report { get; set; } = null!;
    public User Admin { get; set; } = null!;
}
