using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public sealed class MemberBlockConfiguration : IEntityTypeConfiguration<MemberBlock>
{
    public void Configure(EntityTypeBuilder<MemberBlock> builder)
    {
        builder.ToTable("member_blocks", table =>
        {
            table.HasCheckConstraint(
                "ck_member_blocks_not_self",
                "blocker_account_id <> blocked_account_id");
        });
        builder.HasKey(block => new { block.BlockerAccountId, block.BlockedAccountId });
        builder.Property(block => block.BlockerAccountId).HasColumnName("blocker_account_id");
        builder.Property(block => block.BlockedAccountId).HasColumnName("blocked_account_id");
        builder.Property(block => block.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone");
        builder.HasOne(block => block.Blocker)
            .WithMany()
            .HasForeignKey(block => block.BlockerAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(block => block.Blocked)
            .WithMany()
            .HasForeignKey(block => block.BlockedAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(block => block.BlockedAccountId);
    }
}
