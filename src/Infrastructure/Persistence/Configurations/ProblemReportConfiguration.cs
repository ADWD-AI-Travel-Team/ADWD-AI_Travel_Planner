using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public sealed class ProblemReportConfiguration : IEntityTypeConfiguration<ProblemReport>
{
    public void Configure(EntityTypeBuilder<ProblemReport> builder)
    {
        builder.ToTable("problem_reports", table =>
        {
            table.HasCheckConstraint(
                "ck_problem_reports_reason",
                "reason IN ('closed', 'wrong-price', 'too-far', 'not-suitable')");
            table.HasCheckConstraint(
                "ck_problem_reports_note_length",
                "note IS NULL OR char_length(note) <= 500");
        });
        builder.HasKey(r => r.ProblemReportId);
        builder.Property(r => r.ProblemReportId).HasColumnName("problem_report_id");
        builder.Property(r => r.AccountId).HasColumnName("account_id");
        builder.Property(r => r.RunId).HasColumnName("run_id");
        builder.Property(r => r.ScheduleId).HasColumnName("schedule_id");
        builder.Property(r => r.PlaceId).HasColumnName("place_id").HasMaxLength(64).IsRequired();
        builder.Property(r => r.Reason).HasColumnName("reason").HasMaxLength(32).IsRequired();
        builder.Property(r => r.Note).HasColumnName("note").HasMaxLength(500);
        builder.Property(r => r.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone");
        builder.HasOne(r => r.Reporter)
            .WithMany()
            .HasForeignKey(r => r.AccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(r => new { r.RunId, r.CreatedAt });
        builder.HasIndex(r => new { r.AccountId, r.CreatedAt });
    }
}
