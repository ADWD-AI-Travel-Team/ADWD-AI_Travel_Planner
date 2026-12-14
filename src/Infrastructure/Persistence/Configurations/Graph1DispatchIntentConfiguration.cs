using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public sealed class Graph1DispatchIntentConfiguration : IEntityTypeConfiguration<Graph1DispatchIntent>
{
    public void Configure(EntityTypeBuilder<Graph1DispatchIntent> builder)
    {
        builder.ToTable("graph1_dispatch_intents");
        builder.HasKey(intent => intent.RunId);
        builder.Property(intent => intent.RunId).HasColumnName("run_id");
        builder.Property(intent => intent.CommandId).HasColumnName("command_id");
        builder.HasIndex(intent => intent.CommandId).IsUnique();
        builder.HasOne(intent => intent.Run)
            .WithOne()
            .HasForeignKey<Graph1DispatchIntent>(intent => intent.RunId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
