using System.Data;
using System.Text.Json;
using AITravelPlanner.Infrastructure.Graph1;
using Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace AITravelPlanner.ContractTests;

public sealed class Feature4Graph1ActiveGroupReaderTests(Graph1PostgresFixture fixture)
    : IClassFixture<Graph1PostgresFixture>
{
    private static readonly string[] ArtAndFood = ["art", "food"];
    private static readonly string[] History = ["history"];
    private static readonly string[] PlaceP001 = ["p001"];
    private static readonly string[] Changed = ["changed"];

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
    public async Task Context_freezes_each_members_profile_cap_and_distinct_visited_place_ids()
    {
        await using var dbContext = fixture.CreateDbContext();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        var otherId = Guid.NewGuid();
        dbContext.Users.Add(new User
        {
            Id = otherId,
            UserName = $"graph1-{otherId:N}",
            NormalizedUserName = $"GRAPH1-{otherId:N}",
            Email = $"{otherId:N}@example.test",
            NormalizedEmail = $"{otherId:N}@EXAMPLE.TEST",
            PasswordHash = "synthetic-fixture-not-a-login",
            DisplayName = "Synthetic second member",
            Interests = JsonSerializer.SerializeToElement(ArtAndFood)
        });
        dbContext.GroupMemberships.Add(new GroupMembership
        {
            GroupId = fixture.GroupId,
            AccountId = otherId,
            CapVnd = 0
        });
        var placeId = await dbContext.Places.Where(place => place.SourcePlaceId == "p001")
            .Select(place => place.Id).SingleAsync();
        dbContext.CheckIns.AddRange(
            new CheckIn { AccountId = otherId, PlaceId = placeId, LocalDate = new DateOnly(2026, 12, 1) },
            new CheckIn { AccountId = otherId, PlaceId = placeId, LocalDate = new DateOnly(2026, 12, 2) });
        await dbContext.SaveChangesAsync();

        var reader = new Graph1ActiveGroupReader(dbContext);
        var result = await reader.ReadContextForCreationAsync(fixture.AccountId, fixture.SessionId, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(fixture.GroupId, result.Value.GroupId);
        Assert.Equal(1_000_000, result.Value.TotalBudgetVnd);
        Assert.Equal(2, result.Value.Members.Count);
        Assert.Equal(2, result.Value.Members.Select(member => member.TravelerAlias).Distinct().Count());
        var other = Assert.Single(result.Value.Members, member => member.AccountId == otherId);
        Assert.Equal(0, other.CapVnd);
        Assert.Equal(ArtAndFood, other.Interests);
        Assert.Equal(PlaceP001, other.VisitedPlaceIds);
        var owner = Assert.Single(result.Value.Members, member => member.AccountId == fixture.AccountId);
        Assert.Equal(History, owner.Interests);
        Assert.Empty(owner.VisitedPlaceIds);
        var reread = await reader.ReadContextForCreationAsync(fixture.AccountId, fixture.SessionId, CancellationToken.None);
        Assert.True(reread.IsSuccess);
        Assert.Equal(
            result.Value.Members.Select(member => (member.AccountId, member.TravelerAlias)),
            reread.Value.Members.Select(member => (member.AccountId, member.TravelerAlias)));
    }

    [Fact]
    public async Task Context_read_does_not_change_when_profile_is_edited_concurrently()
    {
        await using var dbContext = fixture.CreateDbContext();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        var reader = new Graph1ActiveGroupReader(dbContext);
        var first = await reader.ReadContextForCreationAsync(fixture.AccountId, fixture.SessionId, CancellationToken.None);
        await using var writer = fixture.CreateDbContext();
        var owner = await writer.Users.SingleAsync(user => user.Id == fixture.AccountId);
        var originalInterests = owner.Interests.Clone();

        try
        {
            owner.Interests = JsonSerializer.SerializeToElement(Changed);
            await writer.SaveChangesAsync();
            var second = await reader.ReadContextForCreationAsync(fixture.AccountId, fixture.SessionId, CancellationToken.None);

            Assert.True(first.IsSuccess);
            Assert.True(second.IsSuccess);
            Assert.Equal(History, Assert.Single(first.Value.Members).Interests);
            Assert.Equal(History, Assert.Single(second.Value.Members).Interests);
        }
        finally
        {
            owner.Interests = originalInterests;
            await writer.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task Context_read_rejects_malformed_profile_instead_of_fabricating_interests()
    {
        await using var dbContext = fixture.CreateDbContext();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        var owner = await dbContext.Users.SingleAsync(user => user.Id == fixture.AccountId);
        owner.Interests = JsonSerializer.SerializeToElement(new object[] { "history", 42 });
        await dbContext.SaveChangesAsync();
        var reader = new Graph1ActiveGroupReader(dbContext);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            reader.ReadContextForCreationAsync(fixture.AccountId, fixture.SessionId, CancellationToken.None));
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
