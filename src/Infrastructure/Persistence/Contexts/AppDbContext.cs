using System.Text.Json;
using Domain.Common;
using Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Infrastructure.Persistence.Contexts;

public class AppDbContext : DbContext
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

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
    }

    public override async Task<int> SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        foreach (var entry in ChangeTracker.Entries<BaseEntity>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Entity.CreatedAt = DateTime.UtcNow;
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
