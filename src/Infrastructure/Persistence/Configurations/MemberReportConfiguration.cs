using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public sealed class MemberReportConfiguration : IEntityTypeConfiguration<MemberReport>
{
    public void Configure(EntityTypeBuilder<MemberReport> builder)
    {
        builder.ToTable("member_reports", table =>
        {
            table.HasCheckConstraint(
                "ck_member_reports_target_type",
                "target_type IN ('member', 'post', 'comment')");
            table.HasCheckConstraint(
                "ck_member_reports_reason",
                "reason IN ('harassment', 'spam', 'impersonation', 'inappropriate-content', 'safety-concern', 'other')");
            table.HasCheckConstraint(
                "ck_member_reports_status",
                "status IN ('open', 'resolved')");
            table.HasCheckConstraint(
                "ck_member_reports_details_length",
                "details IS NULL OR char_length(details) <= 500");
        });
        builder.HasKey(report => report.ReportId);
        builder.Property(report => report.ReportId).HasColumnName("report_id");
        builder.Property(report => report.ReporterAccountId).HasColumnName("reporter_account_id");
        builder.Property(report => report.TargetType).HasColumnName("target_type").HasMaxLength(16).IsRequired();
        builder.Property(report => report.TargetId).HasColumnName("target_id");
        builder.Property(report => report.Reason).HasColumnName("reason").HasMaxLength(32).IsRequired();
        builder.Property(report => report.Details).HasColumnName("details").HasMaxLength(500);
        builder.Property(report => report.Status).HasColumnName("status").HasMaxLength(16).IsRequired();
        builder.Property(report => report.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone");
        builder.Property(report => report.ResolvedAt).HasColumnName("resolved_at").HasColumnType("timestamp with time zone");
        builder.HasOne(report => report.Reporter)
            .WithMany()
            .HasForeignKey(report => report.ReporterAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(report => new { report.ReporterAccountId, report.TargetType, report.TargetId })
            .HasFilter("status = 'open'")
            .IsUnique()
            .HasDatabaseName("ix_member_reports_open_unique");
        builder.HasIndex(report => new { report.Status, report.CreatedAt });
        builder.HasIndex(report => new { report.ReporterAccountId, report.CreatedAt });
    }
}
