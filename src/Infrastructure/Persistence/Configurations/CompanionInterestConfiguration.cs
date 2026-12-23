using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public sealed class CompanionInterestConfiguration : IEntityTypeConfiguration<CompanionInterest>
{
    public void Configure(EntityTypeBuilder<CompanionInterest> builder)
    {
        builder.ToTable("companion_interests", table =>
        {
            table.HasCheckConstraint(
                "ck_companion_interests_not_self",
                "sender_account_id <> target_account_id");
        });
        builder.HasKey(item => new { item.SenderAccountId, item.TargetAccountId });
        builder.Property(item => item.SenderAccountId).HasColumnName("sender_account_id");
        builder.Property(item => item.TargetAccountId).HasColumnName("target_account_id");
        builder.Property(item => item.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone");
        builder.HasOne(item => item.Sender)
            .WithMany()
            .HasForeignKey(item => item.SenderAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(item => item.Target)
            .WithMany()
            .HasForeignKey(item => item.TargetAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(item => item.TargetAccountId);
    }
}
