using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public sealed class PlanningMemberConfiguration : IEntityTypeConfiguration<PlanningMember>
{
    public void Configure(EntityTypeBuilder<PlanningMember> builder)
    {
        builder.ToTable("planning_members", table =>
            table.HasCheckConstraint(
                "ck_planning_members_cap_vnd",
                "cap_vnd IS NULL OR cap_vnd BETWEEN 0 AND 1000000000"));
        builder.HasKey(member => new { member.PlanningSessionId, member.AccountId });
        builder.Property(member => member.PlanningSessionId).HasColumnName("planning_session_id");
        builder.Property(member => member.AccountId).HasColumnName("account_id");
        builder.Property(member => member.TravelerAlias).HasColumnName("traveler_alias").IsRequired();
        builder.Property(member => member.ProfileSnapshot).HasColumnName("profile_snapshot").HasColumnType("jsonb");
        builder.Property(member => member.CapVnd).HasColumnName("cap_vnd");

        builder.HasOne(member => member.PlanningSession)
            .WithMany(session => session.Members)
            .HasForeignKey(member => member.PlanningSessionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(member => member.User)
            .WithMany()
            .HasForeignKey(member => member.AccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(member => new { member.PlanningSessionId, member.TravelerAlias }).IsUnique();
        builder.HasIndex(member => member.AccountId);
    }
}
