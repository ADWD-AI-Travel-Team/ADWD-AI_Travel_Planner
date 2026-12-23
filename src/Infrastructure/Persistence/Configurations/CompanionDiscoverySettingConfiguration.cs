using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public sealed class CompanionDiscoverySettingConfiguration : IEntityTypeConfiguration<CompanionDiscoverySetting>
{
    public void Configure(EntityTypeBuilder<CompanionDiscoverySetting> builder)
    {
        builder.ToTable("companion_discovery_settings");
        builder.HasKey(setting => setting.AccountId);
        builder.Property(setting => setting.AccountId).HasColumnName("account_id");
        builder.Property(setting => setting.OptedIn).HasColumnName("opted_in").HasDefaultValue(false);
        builder.Property(setting => setting.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone");
        builder.HasOne(setting => setting.Account)
            .WithOne()
            .HasForeignKey<CompanionDiscoverySetting>(setting => setting.AccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(setting => setting.OptedIn);
    }
}
