namespace Domain.Entities;

/// <summary>One plan per planning session, with pointers to its revisions.</summary>
public sealed class Schedule
{
    public Guid ScheduleId { get; init; } = Guid.NewGuid();
    public Guid PlanningSessionId { get; init; }
    public long CurrentRevision { get; set; } = 1;
    public long? SavedRevision { get; set; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ArchivedAt { get; set; }

    public PlanningSession PlanningSession { get; set; } = null!;
}

/// <summary>Immutable content of one schedule revision.</summary>
public sealed class ScheduleRevision
{
    public Guid ScheduleId { get; init; }
    public long Revision { get; init; }
    public string Days { get; init; } = "[]";
    public string RemovedPinnedPlaceIds { get; init; } = "[]";
    public string ContentHash { get; init; } = string.Empty;
    public Guid EditedByAccountId { get; init; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public string? Preview { get; init; }
    public DateTimeOffset? SavedAt { get; set; }
    public string? SavedEvidence { get; set; }
    public bool PinRemovalAcknowledged { get; set; }

    public Schedule Schedule { get; set; } = null!;
}

/// <summary>Durable per-minute update-attempt counter for F8 working copies.</summary>
public sealed class ScheduleUpdateAttempt
{
    public Guid ScheduleId { get; init; }
    public Guid ActorAccountId { get; init; }
    public DateTimeOffset WindowStart { get; init; }
    public int AttemptCount { get; set; }
}

/// <summary>Idempotency record for one Save submission.</summary>
public sealed class ScheduleMutation
{
    public Guid ScheduleId { get; init; }
    public Guid ActorAccountId { get; init; }
    public Guid MutationId { get; init; }
    public long ExpectedRevision { get; init; }
    public string RequestFingerprint { get; init; } = string.Empty;
    public long ResultRevision { get; init; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}
