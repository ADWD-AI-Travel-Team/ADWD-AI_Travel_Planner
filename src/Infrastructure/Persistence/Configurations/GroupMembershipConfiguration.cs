using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public sealed class GroupMembershipConfiguration : IEntityTypeConfiguration<GroupMembership>
{
    public void Configure(EntityTypeBuilder<GroupMembership> builder)
    {
        builder.ToTable("group_memberships", table =>
            table.HasCheckConstraint(
                "ck_group_memberships_cap_vnd",
                "cap_vnd IS NULL OR cap_vnd BETWEEN 0 AND 1000000000"));
        builder.HasKey(membership => new { membership.GroupId, membership.AccountId });
        builder.Property(membership => membership.GroupId).HasColumnName("group_id");
        builder.Property(membership => membership.AccountId).HasColumnName("account_id");
        builder.Property(membership => membership.CapVnd).HasColumnName("cap_vnd");
        builder.Property(membership => membership.JoinedAt)
            .HasColumnName("joined_at")
            .HasColumnType("timestamp with time zone");

        builder.HasOne(membership => membership.Group)
            .WithMany(group => group.Memberships)
            .HasForeignKey(membership => membership.GroupId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(membership => membership.User)
            .WithMany()
            .HasForeignKey(membership => membership.AccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(membership => membership.AccountId);
    }
}
