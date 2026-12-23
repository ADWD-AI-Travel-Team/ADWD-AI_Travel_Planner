using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public sealed class PostCommentConfiguration : IEntityTypeConfiguration<PostComment>
{
    public void Configure(EntityTypeBuilder<PostComment> builder)
    {
        builder.ToTable("post_comments", table =>
        {
            table.HasCheckConstraint(
                "ck_post_comments_text_length",
                "char_length(text) BETWEEN 1 AND 1000");
        });
        builder.HasKey(comment => comment.CommentId);
        builder.Property(comment => comment.CommentId).HasColumnName("comment_id");
        builder.Property(comment => comment.PostId).HasColumnName("post_id");
        builder.Property(comment => comment.AccountId).HasColumnName("account_id");
        builder.Property(comment => comment.Text).HasColumnName("text").HasMaxLength(1000).IsRequired();
        builder.Property(comment => comment.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone");
        builder.Property(comment => comment.DeletedAt).HasColumnName("deleted_at").HasColumnType("timestamp with time zone");
        builder.HasOne(comment => comment.Post)
            .WithMany(post => post.Comments)
            .HasForeignKey(comment => comment.PostId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(comment => comment.Author)
            .WithMany()
            .HasForeignKey(comment => comment.AccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(comment => new { comment.PostId, comment.CreatedAt, comment.CommentId });
        builder.HasIndex(comment => new { comment.AccountId, comment.CreatedAt });
    }
}
