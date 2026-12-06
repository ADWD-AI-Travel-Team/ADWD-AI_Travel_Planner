using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public class MenuItemConfiguration : IEntityTypeConfiguration<MenuItem>
{
    public void Configure(EntityTypeBuilder<MenuItem> builder)
    {
        builder.ToTable("menu_items");
        builder.ConfigureBaseEntity();
        builder.Property(menuItem => menuItem.SourceItemId)
            .HasColumnName("source_item_id")
            .IsRequired();
        builder.Property(menuItem => menuItem.PlaceId).HasColumnName("place_id");
        builder.Property(menuItem => menuItem.Name).HasColumnName("name");
        builder.Property(menuItem => menuItem.Kind).HasColumnName("kind");
        builder.Property(menuItem => menuItem.PriceVnd).HasColumnName("price_vnd");
        builder.HasIndex(menuItem => new { menuItem.SourceItemId, menuItem.PlaceId }).IsUnique();
    }
}
