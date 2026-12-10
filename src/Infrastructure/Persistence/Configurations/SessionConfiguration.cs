using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public class SessionConfiguration : IEntityTypeConfiguration<Session>
{
    public void Configure(EntityTypeBuilder<Session> builder)
    {
        builder.ToTable("sessions");
        builder.ConfigureBaseEntity();
        builder.Property(session => session.AccountId).HasColumnName("account_id");
        builder.Property(session => session.TokenHash)
            .HasColumnName("token_hash")
            .HasColumnType("bytea");
        builder.Property(session => session.ExpiresAt)
            .HasColumnName("expires_at")
            .HasColumnType("timestamp with time zone");
        builder.Property(session => session.RevokedAt)
            .HasColumnName("revoked_at")
            .HasColumnType("timestamp with time zone");
        builder.Property(session => session.ActiveGroupId).HasColumnName("active_group_id");
        builder.HasIndex(session => session.TokenHash).IsUnique();
        builder.HasOne(session => session.User)
            .WithMany(user => user.Sessions)
            .HasForeignKey(session => session.AccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TravelGroup>()
            .WithMany()
            .HasForeignKey(session => session.ActiveGroupId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
