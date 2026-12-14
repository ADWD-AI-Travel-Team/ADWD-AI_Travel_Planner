namespace Domain.Entities;

public sealed class Graph1DispatchIntent
{
    public Guid RunId { get; init; }
    public Guid CommandId { get; init; }
    public AgentRun Run { get; init; } = null!;
}
