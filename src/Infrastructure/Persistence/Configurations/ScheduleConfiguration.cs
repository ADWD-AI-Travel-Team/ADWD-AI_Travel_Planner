using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public sealed class ScheduleConfiguration : IEntityTypeConfiguration<Schedule>
{
    public void Configure(EntityTypeBuilder<Schedule> builder)
    {
        builder.ToTable("schedules");
        builder.HasKey(schedule => schedule.ScheduleId);
        builder.Property(schedule => schedule.ScheduleId).HasColumnName("schedule_id");
        builder.Property(schedule => schedule.PlanningSessionId).HasColumnName("planning_session_id");
        builder.Property(schedule => schedule.CurrentRevision).HasColumnName("current_revision");
        builder.Property(schedule => schedule.SavedRevision).HasColumnName("saved_revision");
        builder.Property(schedule => schedule.CreatedAt)
            .HasColumnName("created_at").HasColumnType("timestamp with time zone");
        builder.Property(schedule => schedule.UpdatedAt)
            .HasColumnName("updated_at").HasColumnType("timestamp with time zone");
        builder.HasIndex(schedule => schedule.PlanningSessionId).IsUnique();
        builder.HasOne(schedule => schedule.PlanningSession)
            .WithMany()
            .HasForeignKey(schedule => schedule.PlanningSessionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.ToTable(table => table.HasCheckConstraint(
            "ck_schedules_revisions",
            "current_revision >= 1 AND (saved_revision IS NULL OR saved_revision BETWEEN 1 AND current_revision)"));
    }
}

public sealed class ScheduleRevisionConfiguration : IEntityTypeConfiguration<ScheduleRevision>
{
    public void Configure(EntityTypeBuilder<ScheduleRevision> builder)
    {
        builder.ToTable("schedule_revisions");
        builder.HasKey(revision => new { revision.ScheduleId, revision.Revision });
        builder.Property(revision => revision.ScheduleId).HasColumnName("schedule_id");
        builder.Property(revision => revision.Revision).HasColumnName("revision");
        builder.Property(revision => revision.Days).HasColumnName("days").HasColumnType("jsonb");
        builder.Property(revision => revision.RemovedPinnedPlaceIds)
            .HasColumnName("removed_pinned_place_ids").HasColumnType("jsonb");
        builder.Property(revision => revision.ContentHash).HasColumnName("content_hash").HasMaxLength(64);
        builder.Property(revision => revision.EditedByAccountId).HasColumnName("edited_by_account_id");
        builder.Property(revision => revision.CreatedAt)
            .HasColumnName("created_at").HasColumnType("timestamp with time zone");
        builder.Property(revision => revision.Preview).HasColumnName("preview").HasColumnType("jsonb");
        builder.Property(revision => revision.SavedAt)
            .HasColumnName("saved_at").HasColumnType("timestamp with time zone");
        builder.Property(revision => revision.SavedEvidence)
            .HasColumnName("saved_evidence").HasColumnType("jsonb");
        builder.Property(revision => revision.PinRemovalAcknowledged)
            .HasColumnName("pin_removal_acknowledged").HasDefaultValue(false);
        builder.HasIndex(revision => new { revision.ScheduleId, revision.ContentHash });
        builder.HasOne(revision => revision.Schedule)
            .WithMany()
            .HasForeignKey(revision => revision.ScheduleId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ScheduleMutationConfiguration : IEntityTypeConfiguration<ScheduleMutation>
{
    public void Configure(EntityTypeBuilder<ScheduleMutation> builder)
    {
        builder.ToTable("schedule_mutations");
        builder.HasKey(mutation => new { mutation.ScheduleId, mutation.ActorAccountId, mutation.MutationId });
        builder.Property(mutation => mutation.ScheduleId).HasColumnName("schedule_id");
        builder.Property(mutation => mutation.ActorAccountId).HasColumnName("actor_account_id");
        builder.Property(mutation => mutation.MutationId).HasColumnName("mutation_id");
        builder.Property(mutation => mutation.ExpectedRevision).HasColumnName("expected_revision");
        builder.Property(mutation => mutation.RequestFingerprint)
            .HasColumnName("request_fingerprint").HasMaxLength(64);
        builder.Property(mutation => mutation.ResultRevision).HasColumnName("result_revision");
        builder.Property(mutation => mutation.CreatedAt)
            .HasColumnName("created_at").HasColumnType("timestamp with time zone");
        builder.HasOne<Schedule>()
            .WithMany()
            .HasForeignKey(mutation => mutation.ScheduleId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ScheduleUpdateAttemptConfiguration : IEntityTypeConfiguration<ScheduleUpdateAttempt>
{
    public void Configure(EntityTypeBuilder<ScheduleUpdateAttempt> builder)
    {
        builder.ToTable("schedule_update_attempts");
        builder.HasKey(attempt => new
        {
            attempt.ScheduleId,
            attempt.ActorAccountId,
            attempt.WindowStart
        });
        builder.Property(attempt => attempt.ScheduleId).HasColumnName("schedule_id");
        builder.Property(attempt => attempt.ActorAccountId).HasColumnName("actor_account_id");
        builder.Property(attempt => attempt.WindowStart)
            .HasColumnName("window_start").HasColumnType("timestamp with time zone");
        builder.Property(attempt => attempt.AttemptCount).HasColumnName("attempt_count");
        builder.HasOne<Schedule>()
            .WithMany()
            .HasForeignKey(attempt => attempt.ScheduleId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
