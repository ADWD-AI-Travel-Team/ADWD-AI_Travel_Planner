using System.Data;
using AITravelPlanner.Infrastructure.Graph1;
using Microsoft.EntityFrameworkCore;

namespace AITravelPlanner.ContractTests;

public sealed class Feature4Graph1ActiveGroupReaderTests(Graph1PostgresFixture fixture)
    : IClassFixture<Graph1PostgresFixture>
{
    [Fact]
    public async Task Reader_requires_a_consistent_transaction()
    {
        await using var dbContext = fixture.CreateDbContext();
        var reader = new Graph1ActiveGroupReader(dbContext);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            reader.ReadForCreationAsync(fixture.AccountId, fixture.SessionId, CancellationToken.None));

        await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            reader.ReadForCreationAsync(fixture.AccountId, fixture.SessionId, CancellationToken.None));
    }

    [Fact]
    public async Task Reader_loads_the_authenticated_sessions_budget_ready_active_group()
    {
        await using var dbContext = fixture.CreateDbContext();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        var reader = new Graph1ActiveGroupReader(dbContext);

        var result = await reader.ReadForCreationAsync(fixture.AccountId, fixture.SessionId, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(fixture.GroupId, result.Value.GroupId);
        Assert.Equal(1_000_000, result.Value.TotalBudgetVnd);
        var member = Assert.Single(result.Value.Memberships);
        Assert.Equal(fixture.AccountId, member.AccountId);
        Assert.Equal(500_000, member.CapVnd);
    }

    [Fact]
    public async Task Reader_uses_a_consistent_snapshot_when_group_budget_changes_concurrently()
    {
        await using var dbContext = fixture.CreateDbContext();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        await dbContext.Sessions.AsNoTracking().SingleAsync(item => item.Id == fixture.SessionId);
        await using var writer = fixture.CreateDbContext();
        var group = await writer.Groups.SingleAsync(item => item.GroupId == fixture.GroupId);
        var originalTotal = group.TotalBudgetVnd;

        try
        {
            group.TotalBudgetVnd = 2_000_000;
            await writer.SaveChangesAsync();
            var reader = new Graph1ActiveGroupReader(dbContext);

            var result = await reader.ReadForCreationAsync(fixture.AccountId, fixture.SessionId, CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.Equal(originalTotal, result.Value.TotalBudgetVnd);
        }
        finally
        {
            group.TotalBudgetVnd = originalTotal;
            await writer.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task Reader_rejects_a_session_belonging_to_another_account()
    {
        await using var dbContext = fixture.CreateDbContext();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        var reader = new Graph1ActiveGroupReader(dbContext);

        var result = await reader.ReadForCreationAsync(Guid.NewGuid(), fixture.SessionId, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal("https://ai-travel.example/problems/unauthenticated", result.Error.Code);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Reader_rejects_missing_total_or_cap(bool missingTotal)
    {
        await using var dbContext = fixture.CreateDbContext();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        var group = await dbContext.Groups.SingleAsync(item => item.GroupId == fixture.GroupId);
        var member = await dbContext.GroupMemberships.SingleAsync(item =>
            item.GroupId == fixture.GroupId && item.AccountId == fixture.AccountId);
        if (missingTotal)
            group.TotalBudgetVnd = null;
        else
            member.CapVnd = null;
        await dbContext.SaveChangesAsync();
        var reader = new Graph1ActiveGroupReader(dbContext);

        var result = await reader.ReadForCreationAsync(fixture.AccountId, fixture.SessionId, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal("https://ai-travel.example/problems/budget-not-configured", result.Error.Code);
    }

    [Fact]
    public async Task Reader_rejects_missing_active_group_membership()
    {
        await using var dbContext = fixture.CreateDbContext();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        var membership = await dbContext.GroupMemberships.SingleAsync(item =>
            item.GroupId == fixture.GroupId && item.AccountId == fixture.AccountId);
        dbContext.GroupMemberships.Remove(membership);
        await dbContext.SaveChangesAsync();
        var reader = new Graph1ActiveGroupReader(dbContext);

        var result = await reader.ReadForCreationAsync(fixture.AccountId, fixture.SessionId, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal("https://ai-travel.example/problems/group-membership-required", result.Error.Code);
    }
}
