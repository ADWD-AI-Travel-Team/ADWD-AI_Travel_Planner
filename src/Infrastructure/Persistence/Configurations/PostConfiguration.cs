using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public sealed class PostConfiguration : IEntityTypeConfiguration<Post>
{
    public void Configure(EntityTypeBuilder<Post> builder)
    {
        builder.ToTable("posts", table =>
        {
            table.HasCheckConstraint("ck_posts_kind", "kind IN ('moment', 'promotion')");
            table.HasCheckConstraint("ck_posts_text_length", "char_length(text) BETWEEN 1 AND 2000");
            table.HasCheckConstraint("ck_posts_kind_fields", "(kind = 'moment' AND title IS NULL AND moderation_status IS NULL AND withdrawn_at IS NULL) OR (kind = 'promotion' AND title IS NOT NULL AND char_length(title) BETWEEN 1 AND 120 AND moderation_status IN ('pending', 'approved', 'rejected'))");
        });
        builder.HasKey(post => post.PostId);
        builder.Property(post => post.PostId).HasColumnName("post_id");
        builder.Property(post => post.Kind).HasColumnName("kind").HasMaxLength(16).IsRequired();
        builder.Property(post => post.AccountId).HasColumnName("account_id");
        builder.Property(post => post.PlaceId).HasColumnName("place_id");
        builder.Property(post => post.Title).HasColumnName("title").HasMaxLength(120);
        builder.Property(post => post.Text).HasColumnName("text").HasMaxLength(2000).IsRequired();
        builder.Property(post => post.ModerationStatus).HasColumnName("moderation_status").HasMaxLength(16);
        builder.Property(post => post.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone");
        builder.Property(post => post.DeletedAt).HasColumnName("deleted_at").HasColumnType("timestamp with time zone");
        builder.Property(post => post.WithdrawnAt).HasColumnName("withdrawn_at").HasColumnType("timestamp with time zone");
        builder.HasOne<User>().WithMany().HasForeignKey(post => post.AccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(post => post.Place).WithMany().HasForeignKey(post => post.PlaceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(post => new { post.CreatedAt, post.PostId });
        builder.HasIndex(post => new { post.AccountId, post.CreatedAt });
        builder.HasIndex(post => new { post.Kind, post.ModerationStatus, post.WithdrawnAt, post.CreatedAt });
    }
}
