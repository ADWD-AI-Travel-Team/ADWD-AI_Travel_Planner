using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public class PlacePhotoConfiguration : IEntityTypeConfiguration<PlacePhoto>
{
    public void Configure(EntityTypeBuilder<PlacePhoto> builder)
    {
        builder.ToTable("place_photos");
        builder.ConfigureBaseEntity();
        builder.Property(photo => photo.PlaceId).HasColumnName("place_id");
        builder.Property(photo => photo.Url).HasColumnName("url");
        builder.Property(photo => photo.AltText).HasColumnName("alt_text");
        builder.Property(photo => photo.SourceUrl).HasColumnName("source_url");
        builder.Property(photo => photo.License).HasColumnName("license");
        builder.Property(photo => photo.Attribution).HasColumnName("attribution");
        builder.Property(photo => photo.DisplayOrder).HasColumnName("display_order");
        builder.HasIndex(photo => new { photo.PlaceId, photo.DisplayOrder }).IsUnique();
    }
}
