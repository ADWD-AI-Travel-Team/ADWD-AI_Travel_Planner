namespace Domain.Entities;

public sealed class Graph1RepairAttempt
{
    public Guid RunId { get; init; }
    public Guid AttemptId { get; init; }
    public int Round { get; init; }
    public AgentRun Run { get; set; } = null!;
}
