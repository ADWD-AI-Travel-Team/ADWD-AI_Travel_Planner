using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Configuration;

namespace AITravelPlanner.ContractTests;

public sealed class PostPersistenceModelTests
{
    [Fact]
    public void Moments_and_promotions_share_posts_table_with_separate_decision_audit()
    {
        using var context = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql("Host=localhost;Database=model_tests;Username=test;Password=test")
                .Options,
            new ConfigurationBuilder().Build());
        var model = context.GetService<IDesignTimeModel>().Model;

        var post = model.FindEntityType(typeof(Post));
        Assert.NotNull(post);
        Assert.Equal("posts", post.GetTableName());
        Assert.Contains(post.GetCheckConstraints(), c => c.Name == "ck_posts_kind");
        Assert.Contains(post.GetCheckConstraints(), c => c.Name == "ck_posts_kind_fields");
        Assert.Equal("promotion_decisions", model.FindEntityType(typeof(PromotionDecision))?.GetTableName());
        Assert.Equal(typeof(Post), model.FindEntityType(typeof(PromotionDecision))?.FindNavigation(nameof(PromotionDecision.Post))?.TargetEntityType.ClrType);
    }

    [Fact]
    public void Shared_post_model_has_the_required_promotion_fields()
    {
        using var context = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql("Host=localhost;Database=model_tests;Username=test;Password=test")
                .Options,
            new ConfigurationBuilder().Build());
        var post = context.Model.FindEntityType(typeof(Post))!;

        Assert.Equal(typeof(string), post.FindProperty(nameof(Post.Kind))?.ClrType);
        Assert.Equal(typeof(string), post.FindProperty(nameof(Post.Title))?.ClrType);
        Assert.Equal(typeof(string), post.FindProperty(nameof(Post.ModerationStatus))?.ClrType);
        Assert.Equal(typeof(DateTimeOffset?), post.FindProperty(nameof(Post.WithdrawnAt))?.ClrType);
    }
}
