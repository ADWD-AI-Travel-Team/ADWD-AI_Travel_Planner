using System.Text.Json;
using Domain.Common;
using Domain.Entities;
using Infrastructure.Outbox;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Infrastructure.Persistence.Contexts;

public class AppDbContext : IdentityDbContext<User, IdentityRole<Guid>, Guid>
{
    public AppDbContext(
        DbContextOptions<AppDbContext> options,
        IConfiguration configuration)
        : base(options)
    {
        Configuration = configuration;
    }

    public IConfiguration Configuration { get; }

    public DbSet<OutboxMessage> OutboxMessages { get; set; } = null!;
    public DbSet<Place> Places { get; set; } = null!;
    public DbSet<MenuItem> MenuItems { get; set; } = null!;
    public DbSet<PlacePhoto> PlacePhotos { get; set; } = null!;
    public DbSet<Session> Sessions { get; set; } = null!;
    public DbSet<WantToGo> WantToGo { get; set; } = null!;
    public DbSet<CheckIn> CheckIns { get; set; } = null!;
    public DbSet<Review> Reviews { get; set; } = null!;
    public DbSet<TravelGroup> Groups { get; set; } = null!;
    public DbSet<GroupMembership> GroupMemberships { get; set; } = null!;
    public DbSet<GroupInvitation> GroupInvitations { get; set; } = null!;
    public DbSet<GroupMutationReceipt> GroupMutationReceipts { get; set; } = null!;
    public DbSet<PlanningSession> PlanningSessions { get; set; } = null!;
    public DbSet<PlanningMember> PlanningMembers { get; set; } = null!;
    public DbSet<AgentRun> AgentRuns { get; set; } = null!;
    public DbSet<Graph1DispatchIntent> Graph1DispatchIntents { get; set; } = null!;
    public DbSet<Graph1RepairAttempt> Graph1RepairAttempts { get; set; } = null!;
    public DbSet<Schedule> Schedules { get; set; } = null!;
    public DbSet<ScheduleRevision> ScheduleRevisions { get; set; } = null!;
    public DbSet<ScheduleMutation> ScheduleMutations { get; set; } = null!;
    public DbSet<ScheduleUpdateAttempt> ScheduleUpdateAttempts { get; set; } = null!;
    public DbSet<Post> Posts { get; set; } = null!;
    public DbSet<PromotionDecision> PromotionDecisions { get; set; } = null!;
    public DbSet<PostComment> PostComments { get; set; } = null!;
    public DbSet<MemberBlock> MemberBlocks { get; set; } = null!;
    public DbSet<MemberReport> MemberReports { get; set; } = null!;
    public DbSet<ReportResolution> ReportResolutions { get; set; } = null!;
    public DbSet<CompanionDiscoverySetting> CompanionDiscoverySettings { get; set; } = null!;
    public DbSet<CompanionInterest> CompanionInterests { get; set; } = null!;
    public DbSet<CompanionGroupInvitation> CompanionGroupInvitations { get; set; } = null!;
    public DbSet<ProblemReport> ProblemReports { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }

    public override async Task<int> SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var nowUtc = DateTime.UtcNow;

        foreach (var entry in ChangeTracker.Entries<User>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Entity.CreatedAt = now;
                    entry.Entity.UpdatedAt = now;
                    break;
                case EntityState.Modified:
                    entry.Entity.UpdatedAt = now;
                    break;
            }
        }

        foreach (var entry in ChangeTracker.Entries<WantToGo>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.SavedAt = now;
            }
        }

        foreach (var entry in ChangeTracker.Entries<CheckIn>())
        {
            if (entry.State == EntityState.Added && entry.Entity.CheckedInAt == default)
            {
                entry.Entity.CheckedInAt = now;
            }
        }

        foreach (var entry in ChangeTracker.Entries<BaseEntity>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Entity.CreatedAt = nowUtc;
                    entry.Entity.UpdatedAt = nowUtc;
                    break;
                case EntityState.Modified:
                    entry.Entity.SetUpdated();
                    break;
            }
        }

        var domainEventEntries = ChangeTracker
            .Entries<IHasDomainEvents>()
            .Where(entry => entry.Entity.DomainEvents.Count > 0)
            .ToArray();

        foreach (var domainEvent in domainEventEntries
            .SelectMany(entry => entry.Entity.DomainEvents))
        {
            OutboxMessages.Add(new OutboxMessage
            {
                Type = domainEvent.GetType().AssemblyQualifiedName!,
                PayLoad = JsonSerializer.Serialize(domainEvent, domainEvent.GetType())
            });
        }

        var result = await base.SaveChangesAsync(cancellationToken);

        foreach (var entry in domainEventEntries)
        {
            entry.Entity.ClearDomainEvents();
        }

        return result;
    }
}
