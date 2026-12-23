using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public sealed class PromotionDecisionConfiguration : IEntityTypeConfiguration<PromotionDecision>
{
    public void Configure(EntityTypeBuilder<PromotionDecision> builder)
    {
        builder.ToTable("promotion_decisions", table =>
            table.HasCheckConstraint("ck_promotion_decisions_decision", "decision IN ('approved', 'rejected')"));
        builder.HasKey(decision => decision.PostId);
        builder.Property(decision => decision.PostId).HasColumnName("post_id");
        builder.Property(decision => decision.AdminAccountId).HasColumnName("admin_account_id");
        builder.Property(decision => decision.Decision).HasColumnName("decision").HasMaxLength(16).IsRequired();
        builder.Property(decision => decision.Reason).HasColumnName("reason").HasMaxLength(500);
        builder.Property(decision => decision.DecidedAt).HasColumnName("decided_at").HasColumnType("timestamp with time zone");
        builder.HasOne(decision => decision.Post).WithMany(post => post.PromotionDecisions)
            .HasForeignKey(decision => decision.PostId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(decision => decision.AdminAccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(decision => decision.AdminAccountId);
    }
}
