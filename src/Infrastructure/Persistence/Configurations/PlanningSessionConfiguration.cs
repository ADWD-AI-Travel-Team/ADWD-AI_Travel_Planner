using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public sealed class PlanningSessionConfiguration : IEntityTypeConfiguration<PlanningSession>
{
    public void Configure(EntityTypeBuilder<PlanningSession> builder)
    {
        builder.ToTable("planning_sessions", table =>
        {
            table.HasCheckConstraint(
                "ck_planning_sessions_total_budget_vnd",
                "total_budget_vnd IS NULL OR total_budget_vnd BETWEEN 0 AND 1000000000");
            table.HasCheckConstraint(
                "ck_planning_sessions_daily_window",
                "daily_end > daily_start");
        });
        builder.HasKey(session => session.PlanningSessionId);
        builder.Property(session => session.PlanningSessionId).HasColumnName("planning_session_id");
        builder.Property(session => session.OwnerAccountId).HasColumnName("owner_account_id");
        builder.Property(session => session.CreationMode)
            .HasColumnName("creation_mode")
            .HasMaxLength(10)
            .IsRequired();
        builder.Property(session => session.GroupId).HasColumnName("group_id");
        builder.Property(session => session.Dates).HasColumnName("dates").HasColumnType("jsonb");
        builder.Property(session => session.DailyStart).HasColumnName("daily_start").HasColumnType("time without time zone");
        builder.Property(session => session.DailyEnd).HasColumnName("daily_end").HasColumnType("time without time zone");
        builder.Property(session => session.StartingPlaceId).HasColumnName("starting_place_id").IsRequired();
        builder.Property(session => session.ClientSubmissionId).HasColumnName("client_submission_id");
        builder.Property(session => session.CreationFingerprint).HasColumnName("creation_fingerprint").IsRequired();
        builder.Property(session => session.ComparisonRequestKey).HasColumnName("comparison_request_key");
        builder.Property(session => session.OpenedAt).HasColumnName("opened_at").HasColumnType("timestamp with time zone");
        builder.Property(session => session.FirstSavedAt).HasColumnName("first_saved_at").HasColumnType("timestamp with time zone");
        builder.Property(session => session.TotalBudgetVnd).HasColumnName("total_budget_vnd");

        builder.HasOne(session => session.Owner)
            .WithMany()
            .HasForeignKey(session => session.OwnerAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(session => session.Group)
            .WithMany()
            .HasForeignKey(session => session.GroupId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(session => new { session.OwnerAccountId, session.ClientSubmissionId }).IsUnique();
        builder.HasIndex(session => new { session.OwnerAccountId, session.OpenedAt });
    }
}
