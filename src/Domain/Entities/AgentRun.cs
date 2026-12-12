namespace Domain.Entities;

public sealed class AgentRun
{
    public Guid RunId { get; init; } = Guid.NewGuid();
    public Guid PlanningSessionId { get; init; }
    public string Status { get; set; } = "collecting_candidates";
    public int ToolCallCount { get; set; }
    public int RepairRoundCount { get; set; }
    public long ActiveDurationMilliseconds { get; set; }
    public DateTimeOffset StartedAt { get; init; } = DateTimeOffset.UtcNow;

    public PlanningSession PlanningSession { get; set; } = null!;
}
