using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Configuration;

namespace AITravelPlanner.ContractTests;

public sealed class Feature3PersistenceModelTests
{
    [Fact]
    public void Feature3_entities_map_to_the_expected_tables_and_constraints()
    {
        using var dbContext = CreateDbContext();
        var model = dbContext.GetService<IDesignTimeModel>().Model;

        AssertTable(model, typeof(TravelGroup), "groups");
        AssertTable(model, typeof(GroupMembership), "group_memberships");
        AssertTable(model, typeof(GroupInvitation), "group_invitations");
        AssertTable(model, typeof(GroupMutationReceipt), "group_mutation_receipts");

        var group = model.FindEntityType(typeof(TravelGroup))!;
        Assert.Contains(
            group.GetCheckConstraints(),
            constraint => constraint.Name == "ck_groups_total_budget_vnd");
        Assert.Contains(
            group.GetCheckConstraints(),
            constraint => constraint.Name == "ck_groups_revision_positive");

        var membership = model.FindEntityType(typeof(GroupMembership))!;
        Assert.Contains(
            membership.GetCheckConstraints(),
            constraint => constraint.Name == "ck_group_memberships_cap_vnd");

        var invitation = model.FindEntityType(typeof(GroupInvitation))!;
        var activeInvitationIndex = Assert.Single(
            invitation.GetIndexes(),
            index => index.Properties.Single().Name == nameof(GroupInvitation.GroupId));
        Assert.True(activeInvitationIndex.IsUnique);
        Assert.Equal("\"revoked_at\" IS NULL", activeInvitationIndex.GetFilter());
        Assert.Contains(
            invitation.GetIndexes(),
            index => index.IsUnique
                && index.Properties.Single().Name == nameof(GroupInvitation.TokenHash));

        var receipt = model.FindEntityType(typeof(GroupMutationReceipt))!;
        Assert.Contains(
            receipt.GetCheckConstraints(),
            constraint => constraint.Name == "ck_group_mutation_receipts_status");
        var receiptScopeIndex = Assert.Single(
            receipt.GetIndexes(),
            index => index.GetDatabaseName() == "ux_group_mutation_receipts_scope_key");
        Assert.True(receiptScopeIndex.IsUnique);
        Assert.Equal(
            [
                nameof(GroupMutationReceipt.AccountId),
                nameof(GroupMutationReceipt.OperationScope),
                nameof(GroupMutationReceipt.IdempotencyKey)
            ],
            receiptScopeIndex.Properties.Select(property => property.Name));
    }

    [Fact]
    public void Session_active_group_uses_a_restrictive_group_foreign_key()
    {
        using var dbContext = CreateDbContext();
        var model = dbContext.GetService<IDesignTimeModel>().Model;
        var session = model.FindEntityType(typeof(Session))!;
        var foreignKey = Assert.Single(
            session.GetForeignKeys(),
            key => key.Properties.Single().Name == nameof(Session.ActiveGroupId));

        Assert.Equal("groups", foreignKey.PrincipalEntityType.GetTableName());
        Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior);
        Assert.Contains(
            session.GetIndexes(),
            index => index.Properties.Single().Name == nameof(Session.ActiveGroupId));
    }

    private static AppDbContext CreateDbContext()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] =
                    "Host=localhost;Database=model_tests;Username=test;Password=test"
            })
            .Build();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(configuration.GetConnectionString("DefaultConnection"))
            .Options;
        return new AppDbContext(options, configuration);
    }

    private static void AssertTable(
        IModel model,
        Type entityType,
        string expectedTable)
    {
        var entity = model.FindEntityType(entityType);
        Assert.NotNull(entity);
        Assert.Equal(expectedTable, entity.GetTableName());
    }
}
