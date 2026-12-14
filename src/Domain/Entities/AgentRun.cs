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
    public JsonElement? CandidateCatalogSnapshot { get; set; }
    public Guid? CandidateProposalVersion { get; set; }
    public Guid? StagedProposalVersion { get; set; }
    public JsonElement? StagedMenuSnapshot { get; set; }
    public JsonElement? StagedCatalogSnapshot { get; set; }
    public string? StagedCatalogFingerprint { get; set; }
    public JsonElement? ConfirmedSelection { get; set; }
    public int ToolCallCount { get; set; }
    public int RepairRoundCount { get; set; }
    public long ActiveDurationMilliseconds { get; set; }
    public DateTimeOffset StartedAt { get; init; } = DateTimeOffset.UtcNow;
    public Guid? WorkerLeaseId { get; set; }
    public DateTimeOffset? WorkerStartedAt { get; set; }
    public long WorkerFencingToken { get; set; }
    public byte[]? WorkerCapabilityHash { get; set; }
    public DateTimeOffset? WorkerLeaseExpiresAt { get; set; }
    public string? FailureCode { get; set; }

    public PlanningSession PlanningSession { get; set; } = null!;
}
