using System.Text.Json;

namespace Domain.Entities;

public sealed class AgentRun
{
    private static readonly JsonElement EmptyCandidatePool = JsonDocument.Parse("[]").RootElement.Clone();

    public Guid RunId { get; init; } = Guid.NewGuid();
    public Guid PlanningSessionId { get; init; }
    public string Status { get; set; } = "collecting_candidates";
    public JsonElement CandidatePool { get; set; } = EmptyCandidatePool;
    public JsonElement? Candidates { get; set; }
    public JsonElement? CandidateMenuSnapshot { get; set; }
    public JsonElement? ConfirmedSelection { get; set; }
    public int ToolCallCount { get; set; }
    public int RepairRoundCount { get; set; }
    public long ActiveDurationMilliseconds { get; set; }
    public DateTimeOffset StartedAt { get; init; } = DateTimeOffset.UtcNow;

    public PlanningSession PlanningSession { get; set; } = null!;
}
