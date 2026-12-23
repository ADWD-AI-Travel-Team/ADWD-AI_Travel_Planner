namespace Domain.Entities;

public sealed class Post
{
    public Guid PostId { get; set; }
    public string Kind { get; set; } = string.Empty;
    public Guid AccountId { get; set; }
    public Guid? PlaceId { get; set; }
    public string? Title { get; set; }
    public string Text { get; set; } = string.Empty;
    public string? ModerationStatus { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public DateTimeOffset? WithdrawnAt { get; set; }
    public Place? Place { get; set; }
    public ICollection<PromotionDecision> PromotionDecisions { get; set; } = new List<PromotionDecision>();
    public ICollection<PostComment> Comments { get; set; } = new List<PostComment>();
}
