using System.Text.Json;

namespace Domain.Entities;

public sealed class PlanningMember
{
    private static readonly JsonElement EmptyProfile = JsonDocument.Parse("{}").RootElement.Clone();

    public Guid PlanningSessionId { get; init; }
    public Guid AccountId { get; init; }
    public string TravelerAlias { get; set; } = string.Empty;
    public JsonElement ProfileSnapshot { get; set; } = EmptyProfile;
    public long? CapVnd { get; set; }

    public PlanningSession PlanningSession { get; set; } = null!;
    public User User { get; set; } = null!;
}
