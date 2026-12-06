using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public class CheckInConfiguration : IEntityTypeConfiguration<CheckIn>
{
    public void Configure(EntityTypeBuilder<CheckIn> builder)
    {
        builder.ToTable("check_ins");
        builder.ConfigureBaseEntity();
        builder.Property(checkIn => checkIn.AccountId).HasColumnName("account_id");
        builder.Property(checkIn => checkIn.PlaceId).HasColumnName("place_id");
        builder.Property(checkIn => checkIn.CheckedInAt)
            .HasColumnName("checked_in_at")
            .HasColumnType("timestamp with time zone");
        builder.Property(checkIn => checkIn.LocalDate)
            .HasColumnName("local_date")
            .HasColumnType("date");
        builder.HasIndex(checkIn => new { checkIn.AccountId, checkIn.PlaceId, checkIn.LocalDate })
            .IsUnique();
        builder.HasOne(checkIn => checkIn.User)
            .WithMany(user => user.CheckIns)
            .HasForeignKey(checkIn => checkIn.AccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(checkIn => checkIn.Place)
            .WithMany()
            .HasForeignKey(checkIn => checkIn.PlaceId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
