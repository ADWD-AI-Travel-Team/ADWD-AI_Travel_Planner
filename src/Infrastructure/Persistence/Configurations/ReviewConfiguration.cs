using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public class ReviewConfiguration : IEntityTypeConfiguration<Review>
{
    public void Configure(EntityTypeBuilder<Review> builder)
    {
        builder.ToTable("reviews");
        builder.ConfigureBaseEntity();
        builder.Property(review => review.AccountId).HasColumnName("account_id");
        builder.Property(review => review.PlaceId).HasColumnName("place_id");
        builder.Property(review => review.Rating).HasColumnName("rating");
        builder.Property(review => review.Revision).HasColumnName("revision");
        builder.HasIndex(review => new { review.AccountId, review.PlaceId }).IsUnique();
        builder.HasOne(review => review.User)
            .WithMany(user => user.Reviews)
            .HasForeignKey(review => review.AccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(review => review.Place)
            .WithMany()
            .HasForeignKey(review => review.PlaceId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
