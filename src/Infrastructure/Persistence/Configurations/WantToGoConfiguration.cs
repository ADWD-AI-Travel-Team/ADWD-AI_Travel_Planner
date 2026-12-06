using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public class WantToGoConfiguration : IEntityTypeConfiguration<WantToGo>
{
    public void Configure(EntityTypeBuilder<WantToGo> builder)
    {
        builder.ToTable("want_to_go");
        builder.ConfigureBaseEntity();
        builder.Property(item => item.AccountId).HasColumnName("account_id");
        builder.Property(item => item.PlaceId).HasColumnName("place_id");
        builder.Property(item => item.SavedAt)
            .HasColumnName("saved_at")
            .HasColumnType("timestamp with time zone");
        builder.HasOne(item => item.User)
            .WithMany(user => user.WantToGoPlaces)
            .HasForeignKey(item => item.AccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(item => item.Place)
            .WithMany()
            .HasForeignKey(item => item.PlaceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(item => new { item.AccountId, item.SavedAt, item.PlaceId });
        builder.HasIndex(item => new { item.AccountId, item.PlaceId }).IsUnique();
    }
}
