using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public sealed class CompanionGroupInvitationConfiguration : IEntityTypeConfiguration<CompanionGroupInvitation>
{
    public void Configure(EntityTypeBuilder<CompanionGroupInvitation> builder)
    {
        builder.ToTable("companion_group_invitations");
        builder.HasKey(inv => inv.InviteId);
        builder.Property(inv => inv.InviteId).HasColumnName("invite_id");
        builder.Property(inv => inv.SenderAccountId).HasColumnName("sender_account_id");
        builder.Property(inv => inv.TargetAccountId).HasColumnName("target_account_id");
        builder.Property(inv => inv.GroupId).HasColumnName("group_id");
        builder.Property(inv => inv.GroupName).HasColumnName("group_name").HasMaxLength(80).IsRequired();
        builder.Property(inv => inv.InvitationUrl).HasColumnName("invitation_url").HasMaxLength(1024).IsRequired();
        builder.Property(inv => inv.ExpiresAt).HasColumnName("expires_at").HasColumnType("timestamp with time zone");
        builder.Property(inv => inv.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone");
        builder.HasOne(inv => inv.Sender)
            .WithMany()
            .HasForeignKey(inv => inv.SenderAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(inv => inv.Target)
            .WithMany()
            .HasForeignKey(inv => inv.TargetAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(inv => inv.Group)
            .WithMany()
            .HasForeignKey(inv => inv.GroupId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(inv => new { inv.SenderAccountId, inv.TargetAccountId });
        builder.HasIndex(inv => new { inv.TargetAccountId, inv.CreatedAt });
    }
}
