using Domain.Common;
using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace AITravelPlanner.ContractTests;

public sealed class IdentityUserModelTests
{
    [Fact]
    public void AppDbContext_maps_identity_user_with_guid_key()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=identity_model_test;Username=test;Password=test")
            .Options;

        using var context = new AppDbContext(options, new ConfigurationBuilder().Build());

        var userEntity = context.Model.FindEntityType(typeof(User));

        Assert.NotNull(userEntity);
        Assert.Equal(typeof(Guid), userEntity.FindPrimaryKey()?.Properties.Single().ClrType);
        Assert.Equal("AspNetUsers", userEntity.GetTableName());
        Assert.Equal("id", userEntity.FindProperty(nameof(User.Id))?.GetColumnName());
        Assert.DoesNotContain(context.Model.GetEntityTypes(), entity => entity.GetTableName() == "accounts");
    }

    [Fact]
    public void Persisted_domain_entities_use_guid_base_entity_keys()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=identity_model_test;Username=test;Password=test")
            .Options;

        using var context = new AppDbContext(options, new ConfigurationBuilder().Build());

        var entityTypes = new[]
        {
            typeof(Place),
            typeof(MenuItem),
            typeof(PlacePhoto),
            typeof(Session),
            typeof(WantToGo),
            typeof(CheckIn),
            typeof(Review)
        };

        foreach (var clrType in entityTypes)
        {
            var entity = context.Model.FindEntityType(clrType);
            Assert.NotNull(entity);
            Assert.Equal(typeof(Guid), entity.FindPrimaryKey()?.Properties.Single().ClrType);
            Assert.Equal("id", entity.FindPrimaryKey()?.Properties.Single().GetColumnName());
            Assert.True(typeof(BaseEntity).IsAssignableFrom(clrType));
        }

        var menuItem = context.Model.FindEntityType(typeof(MenuItem));
        Assert.Equal(typeof(Guid), menuItem?.FindProperty(nameof(MenuItem.PlaceId))?.ClrType);

        var wantToGo = context.Model.FindEntityType(typeof(WantToGo));
        Assert.Contains(
            wantToGo!.GetIndexes(),
            index => index.IsUnique
                && index.Properties.Select(property => property.Name)
                    .SequenceEqual(new[] { nameof(WantToGo.AccountId), nameof(WantToGo.PlaceId) }));
    }

    [Fact]
    public void Base_entity_generates_guid_ids_for_new_entities()
    {
        var first = new Place();
        var second = new Place();

        Assert.NotEqual(Guid.Empty, first.Id);
        Assert.NotEqual(first.Id, second.Id);
    }
}
