using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public class PlaceConfiguration : IEntityTypeConfiguration<Place>
{
    public void Configure(EntityTypeBuilder<Place> builder)
    {
        builder.ToTable("places");
        builder.ConfigureBaseEntity();
        builder.Property(place => place.SourcePlaceId)
            .HasColumnName("source_place_id")
            .IsRequired();
        builder.Property(place => place.Name).HasColumnName("name");
        builder.Property(place => place.NameEn).HasColumnName("name_en");
        builder.Property(place => place.CategoryCode).HasColumnName("category_code");
        builder.Property(place => place.CategoryLabel).HasColumnName("category_label");
        builder.Property(place => place.DistrictName).HasColumnName("district_name");
        builder.Property(place => place.Address).HasColumnName("address");
        builder.Property(place => place.Description).HasColumnName("description");
        builder.Property(place => place.Latitude)
            .HasColumnName("latitude")
            .HasColumnType("numeric");
        builder.Property(place => place.Longitude)
            .HasColumnName("longitude")
            .HasColumnType("numeric");
        builder.Property(place => place.CoordinatePrecision).HasColumnName("coordinate_precision");
        builder.Property(place => place.PriceLevel).HasColumnName("price_level");
        builder.Property(place => place.TicketPriceVnd).HasColumnName("ticket_price_vnd");
        builder.Property(place => place.IndoorOutdoor).HasColumnName("indoor_outdoor");
        builder.Property(place => place.TypicalDurationMin).HasColumnName("typical_duration_min");
        builder.Property(place => place.OpeningHours)
            .HasColumnName("opening_hours")
            .HasColumnType("jsonb");
        builder.Property(place => place.OpeningHoursNote).HasColumnName("opening_hours_note");
        builder.Property(place => place.Interests)
            .HasColumnName("interests")
            .HasColumnType("text[]")
            .IsRequired();
        builder.Property(place => place.Sources)
            .HasColumnName("sources")
            .HasColumnType("jsonb")
            .IsRequired();
        builder.Property(place => place.PublicationState).HasColumnName("publication_state");
        builder.Property(place => place.PlanningRestricted)
            .HasColumnName("planning_restricted")
            .HasDefaultValue(false);
        builder.Property(place => place.MenuDataState).HasColumnName("menu_data_state");
        builder.HasIndex(place => place.SourcePlaceId).IsUnique();
        builder.HasMany(place => place.MenuItems)
            .WithOne(menuItem => menuItem.Place)
            .HasForeignKey(menuItem => menuItem.PlaceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(place => place.Photos)
            .WithOne(photo => photo.Place)
            .HasForeignKey(photo => photo.PlaceId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
