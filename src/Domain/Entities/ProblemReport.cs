namespace Domain.Entities;

public sealed class ProblemReport
{
    public Guid ProblemReportId { get; set; }
    public Guid AccountId { get; set; }
    public Guid RunId { get; set; }
    public Guid? ScheduleId { get; set; }
    public string PlaceId { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public string? Note { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public User Reporter { get; set; } = null!;
}
