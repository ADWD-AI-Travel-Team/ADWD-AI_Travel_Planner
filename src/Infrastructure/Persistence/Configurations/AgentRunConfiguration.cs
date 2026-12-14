using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public sealed class AgentRunConfiguration : IEntityTypeConfiguration<AgentRun>
{
    public void Configure(EntityTypeBuilder<AgentRun> builder)
    {
        builder.ToTable("agent_runs");
        builder.HasKey(run => run.RunId);
        builder.Property(run => run.RunId).HasColumnName("run_id");
        builder.Property(run => run.PlanningSessionId).HasColumnName("planning_session_id");
        builder.Property(run => run.Status).HasColumnName("status").HasMaxLength(40);
        builder.Property(run => run.CandidatePool)
            .HasColumnName("candidate_pool")
            .HasColumnType("jsonb")
            .HasDefaultValueSql("'[]'::jsonb");
        builder.Property(run => run.Candidates)
            .HasColumnName("candidates")
            .HasColumnType("jsonb");
        builder.Property(run => run.CandidateMenuSnapshot)
            .HasColumnName("candidate_menu_snapshot")
            .HasColumnType("jsonb");
        builder.Property(run => run.CandidateCatalogSnapshot)
            .HasColumnName("candidate_catalog_snapshot")
            .HasColumnType("jsonb");
        builder.Property(run => run.CandidateProposalVersion).HasColumnName("candidate_proposal_version");
        builder.Property(run => run.StagedProposalVersion).HasColumnName("staged_proposal_version");
        builder.Property(run => run.StagedMenuSnapshot).HasColumnName("staged_menu_snapshot").HasColumnType("jsonb");
        builder.Property(run => run.StagedCatalogSnapshot).HasColumnName("staged_catalog_snapshot").HasColumnType("jsonb");
        builder.Property(run => run.StagedCatalogFingerprint).HasColumnName("staged_catalog_fingerprint");
        builder.Property(run => run.ConfirmedSelection)
            .HasColumnName("confirmed_selection")
            .HasColumnType("jsonb");
        builder.Property(run => run.ToolCallCount).HasColumnName("tool_call_count");
        builder.Property(run => run.RepairRoundCount).HasColumnName("repair_round_count");
        builder.Property(run => run.ActiveDurationMilliseconds).HasColumnName("active_duration_ms");
        builder.Property(run => run.StartedAt).HasColumnName("started_at").HasColumnType("timestamp with time zone");
        builder.Property(run => run.WorkerLeaseId).HasColumnName("worker_lease_id");
        builder.Property(run => run.WorkerStartedAt)
            .HasColumnName("worker_started_at")
            .HasColumnType("timestamp with time zone");
        builder.Property(run => run.WorkerFencingToken).HasColumnName("worker_fencing_token");
        builder.Property(run => run.WorkerCapabilityHash).HasColumnName("worker_capability_hash");
        builder.Property(run => run.WorkerLeaseExpiresAt)
            .HasColumnName("worker_lease_expires_at")
            .HasColumnType("timestamp with time zone");
        builder.Property(run => run.FailureCode).HasColumnName("failure_code");
        builder.HasOne(run => run.PlanningSession)
            .WithOne(session => session.AgentRun)
            .HasForeignKey<AgentRun>(run => run.PlanningSessionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(run => run.PlanningSessionId).IsUnique();
    }
}
