namespace Domain.Entities;

public sealed class PostComment
{
    public Guid CommentId { get; set; }
    public Guid PostId { get; set; }
    public Guid AccountId { get; set; }
    public string Text { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public Post Post { get; set; } = null!;
    public User Author { get; set; } = null!;
}
