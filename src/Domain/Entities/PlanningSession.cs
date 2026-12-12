using System.Text.Json;

namespace Domain.Entities;

public sealed class PlanningSession
{
    private static readonly JsonElement EmptyDates = JsonDocument.Parse("[]").RootElement.Clone();

    public Guid PlanningSessionId { get; init; } = Guid.NewGuid();
    public Guid OwnerAccountId { get; init; }
    public string CreationMode { get; set; } = "agent";
    public Guid GroupId { get; init; }
    public JsonElement Dates { get; set; } = EmptyDates;
    public TimeOnly DailyStart { get; set; }
    public TimeOnly DailyEnd { get; set; }
    public string StartingPlaceId { get; set; } = string.Empty;
    public Guid ClientSubmissionId { get; init; }
    public string CreationFingerprint { get; set; } = string.Empty;
    public string? ComparisonRequestKey { get; set; }
    public DateTimeOffset OpenedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? FirstSavedAt { get; set; }
    public long? TotalBudgetVnd { get; set; }

    public User Owner { get; set; } = null!;
    public TravelGroup Group { get; set; } = null!;
    public ICollection<PlanningMember> Members { get; set; } = [];
    public AgentRun? AgentRun { get; set; }
}
