using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public sealed class GroupInvitationConfiguration : IEntityTypeConfiguration<GroupInvitation>
{
    public void Configure(EntityTypeBuilder<GroupInvitation> builder)
    {
        builder.ToTable("group_invitations");
        builder.HasKey(invitation => invitation.InvitationId);
        builder.Property(invitation => invitation.InvitationId).HasColumnName("invitation_id");
        builder.Property(invitation => invitation.GroupId).HasColumnName("group_id");
        builder.Property(invitation => invitation.TokenHash)
            .HasColumnName("token_hash")
            .HasColumnType("bytea")
            .IsRequired();
        builder.Property(invitation => invitation.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamp with time zone");
        builder.Property(invitation => invitation.ExpiresAt)
            .HasColumnName("expires_at")
            .HasColumnType("timestamp with time zone");
        builder.Property(invitation => invitation.RevokedAt)
            .HasColumnName("revoked_at")
            .HasColumnType("timestamp with time zone");

        builder.HasOne(invitation => invitation.Group)
            .WithMany(group => group.Invitations)
            .HasForeignKey(invitation => invitation.GroupId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(invitation => invitation.TokenHash).IsUnique();
        builder.HasIndex(invitation => invitation.GroupId)
            .IsUnique()
            .HasFilter("\"revoked_at\" IS NULL");
        builder.HasIndex(invitation => invitation.ExpiresAt);
    }
}
