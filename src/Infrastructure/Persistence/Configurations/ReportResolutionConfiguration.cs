using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public sealed class ReportResolutionConfiguration : IEntityTypeConfiguration<ReportResolution>
{
    public void Configure(EntityTypeBuilder<ReportResolution> builder)
    {
        builder.ToTable("report_resolutions", table =>
        {
            table.HasCheckConstraint(
                "ck_report_resolutions_decision",
                "decision IN ('no-action', 'remove-content', 'suspend-account')");
            table.HasCheckConstraint(
                "ck_report_resolutions_note_length",
                "char_length(internal_note) BETWEEN 1 AND 500");
        });
        builder.HasKey(res => res.ReportId);
        builder.Property(res => res.ReportId).HasColumnName("report_id");
        builder.Property(res => res.AdminAccountId).HasColumnName("admin_account_id");
        builder.Property(res => res.Decision).HasColumnName("decision").HasMaxLength(24).IsRequired();
        builder.Property(res => res.InternalNote).HasColumnName("internal_note").HasMaxLength(500).IsRequired();
        builder.Property(res => res.ResolvedAt).HasColumnName("resolved_at").HasColumnType("timestamp with time zone");
        builder.HasOne(res => res.Report)
            .WithOne(report => report.Resolution)
            .HasForeignKey<ReportResolution>(res => res.ReportId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(res => res.Admin)
            .WithMany()
            .HasForeignKey(res => res.AdminAccountId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
