using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public sealed class Graph1RepairAttemptConfiguration : IEntityTypeConfiguration<Graph1RepairAttempt>
{
    public void Configure(EntityTypeBuilder<Graph1RepairAttempt> builder)
    {
        builder.ToTable("graph1_repair_attempts");
        builder.HasKey(attempt => new { attempt.RunId, attempt.AttemptId });
        builder.Property(attempt => attempt.RunId).HasColumnName("run_id");
        builder.Property(attempt => attempt.AttemptId).HasColumnName("attempt_id");
        builder.Property(attempt => attempt.Round).HasColumnName("round");
        builder.HasIndex(attempt => new { attempt.RunId, attempt.Round }).IsUnique();
        builder.HasOne(attempt => attempt.Run).WithMany().HasForeignKey(attempt => attempt.RunId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
