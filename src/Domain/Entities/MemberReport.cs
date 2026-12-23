namespace Domain.Entities;

public sealed class MemberReport
{
    public Guid ReportId { get; set; }
    public Guid ReporterAccountId { get; set; }
    public string TargetType { get; set; } = string.Empty;
    public Guid TargetId { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string? Details { get; set; }
    public string Status { get; set; } = "open";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
    public User Reporter { get; set; } = null!;
    public ReportResolution? Resolution { get; set; }
}
