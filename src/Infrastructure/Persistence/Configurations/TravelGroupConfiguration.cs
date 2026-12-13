using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public sealed class TravelGroupConfiguration : IEntityTypeConfiguration<TravelGroup>
{
    public void Configure(EntityTypeBuilder<TravelGroup> builder)
    {
        builder.ToTable("groups", table =>
        {
            table.HasCheckConstraint(
                "ck_groups_total_budget_vnd",
                "total_budget_vnd IS NULL OR total_budget_vnd BETWEEN 0 AND 1000000000");
            table.HasCheckConstraint("ck_groups_revision_positive", "revision >= 1");
        });
        builder.HasKey(group => group.GroupId);
        builder.Property(group => group.GroupId).HasColumnName("group_id");
        builder.Property(group => group.CreatorAccountId).HasColumnName("creator_account_id");
        builder.Property(group => group.Name)
            .HasColumnName("name")
            .HasMaxLength(80)
            .IsRequired();
        builder.Property(group => group.TotalBudgetVnd).HasColumnName("total_budget_vnd");
        builder.Property(group => group.Revision)
            .HasColumnName("revision")
            .HasDefaultValue(1L);
        builder.Property(group => group.Graph1MembershipRevision)
            .HasColumnName("graph1_membership_revision")
            .HasDefaultValue(0L)
            .ValueGeneratedOnAddOrUpdate();
        builder.Property(group => group.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamp with time zone");

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(group => group.CreatorAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(group => new { group.CreatedAt, group.GroupId });
    }
}
