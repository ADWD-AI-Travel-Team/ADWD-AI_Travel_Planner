using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Configuration;

namespace AITravelPlanner.ContractTests;

public sealed class Feature4PlanningContextPersistenceTests
{
    [Theory]
    [InlineData("Candidates", "candidates")]
    [InlineData("CandidateMenuSnapshot", "candidate_menu_snapshot")]
    public void Candidate_run_state_maps_as_nullable_jsonb(string propertyName, string columnName)
    {
        using var dbContext = CreateDbContext();
        var model = dbContext.GetService<IDesignTimeModel>().Model;
        var run = model.FindEntityType(typeof(AgentRun))!;
        var property = run.FindProperty(propertyName);

        Assert.NotNull(property);
        Assert.Equal(columnName, property.GetColumnName(StoreObjectIdentifier.Table("agent_runs", null)));
        Assert.Equal("jsonb", property.GetColumnType());
        Assert.True(property.IsNullable);
    }

    [Fact]
    public void Planning_budget_context_maps_to_its_own_tables_and_constraints()
    {
        using var dbContext = CreateDbContext();
        var model = dbContext.GetService<IDesignTimeModel>().Model;

        AssertTable(model, typeof(PlanningSession), "planning_sessions");
        AssertTable(model, typeof(PlanningMember), "planning_members");
        AssertTable(model, typeof(AgentRun), "agent_runs");

        var session = model.FindEntityType(typeof(PlanningSession))!;
        Assert.Contains(
            session.GetCheckConstraints(),
            constraint => constraint.Name == "ck_planning_sessions_total_budget_vnd");
        Assert.Contains(
            session.GetIndexes(),
            index => index.IsUnique
                && index.Properties.Select(property => property.Name)
                    .SequenceEqual(
                    [
                        nameof(PlanningSession.OwnerAccountId),
                        nameof(PlanningSession.ClientSubmissionId)
                    ]));

        var member = model.FindEntityType(typeof(PlanningMember))!;
        Assert.Contains(
            member.GetCheckConstraints(),
            constraint => constraint.Name == "ck_planning_members_cap_vnd");
        Assert.Contains(
            member.GetIndexes(),
            index => index.IsUnique
                && index.Properties.Select(property => property.Name)
                    .SequenceEqual(
                    [
                        nameof(PlanningMember.PlanningSessionId),
                        nameof(PlanningMember.TravelerAlias)
                    ]));

        var run = model.FindEntityType(typeof(AgentRun))!;
        var sessionForeignKey = Assert.Single(
            run.GetForeignKeys(),
            foreignKey => foreignKey.Properties.Single().Name == nameof(AgentRun.PlanningSessionId));
        Assert.Equal("planning_sessions", sessionForeignKey.PrincipalEntityType.GetTableName());
        Assert.True(Assert.Single(run.GetIndexes()).IsUnique);

        var agentRunTable = StoreObjectIdentifier.Table("agent_runs", null);
        var candidatePool = run.FindProperty(nameof(AgentRun.CandidatePool))!;
        Assert.Equal("candidate_pool", candidatePool.GetColumnName(agentRunTable));
        Assert.Equal("jsonb", candidatePool.GetColumnType());
        Assert.False(candidatePool.IsNullable);

        var confirmedSelection = run.FindProperty(nameof(AgentRun.ConfirmedSelection))!;
        Assert.Equal("confirmed_selection", confirmedSelection.GetColumnName(agentRunTable));
        Assert.Equal("jsonb", confirmedSelection.GetColumnType());
        Assert.True(confirmedSelection.IsNullable);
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
