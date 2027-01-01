using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AITravelPlanner.Application.Places;
using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Testcontainers.PostgreSql;

namespace AITravelPlanner.ContractTests;

public sealed class Graph1PostgresFixture : IAsyncLifetime
{
    private static readonly string[] History = ["history"];
    private static readonly string[] OpeningHours = ["09:00", "21:00"];

    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:16-alpine")
        .WithDatabase("graph1_contract")
        .WithUsername("graph1_test")
        .WithPassword(Guid.NewGuid().ToString("N"))
        .WithCommand("-c", "track_commit_timestamp=on")
        .WithCreateParameterModifier(parameters =>
        {
            var bindings = parameters.HostConfig?.PortBindings
                ?? throw new InvalidOperationException("The PostgreSQL port binding is missing.");
            if (!bindings.TryGetValue("5432/tcp", out var postgresBindings) || postgresBindings.Count == 0)
            {
                throw new InvalidOperationException("The PostgreSQL port binding is missing.");
            }

            foreach (var binding in postgresBindings)
            {
                binding.HostIP = "127.0.0.1";
            }
        })
        .Build();

    private Graph1TestHost? host;

    public Guid AccountId { get; } = Guid.NewGuid();
    public Guid GroupId { get; } = Guid.NewGuid();
    public Guid SessionId { get; } = Guid.NewGuid();
    public string SessionCookie => $"session_id={SessionId:N}";

    public async Task InitializeAsync()
    {
        try
        {
            await postgres.StartAsync();
            await using var dbContext = CreateDbContext();
            await dbContext.Database.MigrateAsync();
            await SeedAsync(dbContext);

            host = new Graph1TestHost(postgres.GetConnectionString());
            using var client = CreateClient();
            using var request = new HttpRequestMessage(HttpMethod.Get, "/me/active-group");
            request.Headers.Add("Cookie", SessionCookie);
            using var response = await client.SendAsync(request);
            Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
            using var activeGroup = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal(GroupId, activeGroup.RootElement.GetProperty("groupId").GetGuid());

            using var groupRequest = new HttpRequestMessage(HttpMethod.Get, $"/groups/{GroupId:D}");
            groupRequest.Headers.Add("Cookie", SessionCookie);
            using var groupResponse = await client.SendAsync(groupRequest);
            Assert.Equal(System.Net.HttpStatusCode.OK, groupResponse.StatusCode);
            using var group = JsonDocument.Parse(await groupResponse.Content.ReadAsStringAsync());
            Assert.True(group.RootElement.GetProperty("budgetReady").GetBoolean());
            Assert.Equal(1, group.RootElement.GetProperty("memberCount").GetInt32());

            using var scope = host.Services.CreateScope();
            var catalog = scope.ServiceProvider.GetRequiredService<IPlaceCatalog>();
            var places = await catalog.ReadAsync(CancellationToken.None);
            var eligible = places.Where(place =>
                PlacePlanningEligibility.IsPublic(place)
                && PlacePlanningEligibility.HasValidPublicData(place)
                && PlacePlanningEligibility.GetEligibility(place).Eligible).ToArray();
            Assert.Equal(8, eligible.Length);
            Assert.Contains(eligible, place => place.SourcePlaceId == "p001");
        }
        catch
        {
            try
            {
                if (host is not null)
                {
                    await host.DisposeAsync();
                }
            }
            finally
            {
                await postgres.DisposeAsync();
            }

            throw;
        }
    }

    public async Task DisposeAsync()
    {
        try
        {
            if (host is not null)
            {
                await host.DisposeAsync();
            }
        }
        finally
        {
            await postgres.DisposeAsync();
        }
    }

    public HttpClient CreateClient()
        => (host ?? throw new InvalidOperationException("The Graph 1 test host is not initialized."))
            .CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                AllowAutoRedirect = false,
                HandleCookies = false
            });

    public WebApplicationFactory<Program> CreateHost(TimeProvider timeProvider, IInterceptor? interceptor = null)
        => new Graph1TestHost(postgres.GetConnectionString(), timeProvider, interceptor);

    public AppDbContext CreateDbContext()
    {
        var connectionString = postgres.GetConnectionString();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = connectionString
            })
            .Build();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString)
            .Options;
        return new AppDbContext(options, configuration);
    }

    private async Task SeedAsync(AppDbContext dbContext)
    {
        dbContext.Users.Add(new User
        {
            Id = AccountId,
            UserName = "graph1-fixture",
            NormalizedUserName = "GRAPH1-FIXTURE",
            Email = "graph1@example.test",
            NormalizedEmail = "GRAPH1@EXAMPLE.TEST",
            PasswordHash = "synthetic-fixture-not-a-login",
            DisplayName = "Synthetic member",
            Interests = JsonSerializer.SerializeToElement(History),
            Status = "active"
        });
        await dbContext.SaveChangesAsync();

        dbContext.Groups.Add(new TravelGroup
        {
            GroupId = GroupId,
            CreatorAccountId = AccountId,
            Name = "Synthetic group",
            TotalBudgetVnd = 1_000_000,
            Memberships =
            [
                new GroupMembership
                {
                    GroupId = GroupId,
                    AccountId = AccountId,
                    CapVnd = 500_000
                }
            ]
        });
        await dbContext.SaveChangesAsync();

        dbContext.Sessions.Add(new Session
        {
            Id = SessionId,
            AccountId = AccountId,
            ActiveGroupId = GroupId,
            TokenHash = SHA256.HashData(Encoding.UTF8.GetBytes(SessionId.ToString("N"))),
            ExpiresAt = DateTimeOffset.UtcNow.AddHours(1)
        });

        var days = new[] { "mon", "tue", "wed", "thu", "fri", "sat", "sun" };
        var hours = days.ToDictionary(day => day, _ => new[] { OpeningHours });
        foreach (var id in Enumerable.Range(1, 8))
        {
            var place = new Place
            {
                SourcePlaceId = $"p{id:D3}",
                Name = $"Synthetic museum {id}",
                CategoryCode = "museum",
                CategoryLabel = "Museum",
                DistrictName = "District 1",
                Address = "Synthetic address",
                Description = "Synthetic description",
                Latitude = 10.77m,
                Longitude = 106.69m,
                CoordinatePrecision = "poi",
                IndoorOutdoor = "indoor",
                PriceLevel = 1,
                TicketPriceVnd = 0,
                TypicalDurationMin = 60,
                OpeningHours = JsonSerializer.SerializeToElement(hours),
                Interests = ["history"],
                Sources = JsonSerializer.SerializeToElement(Array.Empty<object>()),
                PublicationState = "published",
                MenuDataState = "valid"
            };
            place.MenuItems.Add(new MenuItem
            {
                SourceItemId = $"p{id:D3}-m1",
                Name = "Synthetic entry",
                Kind = "ticket",
                PriceVnd = 0
            });
            dbContext.Places.Add(place);
        }

        await dbContext.SaveChangesAsync();
    }

    private sealed class Graph1TestHost(
        string connectionString,
        TimeProvider? timeProvider = null,
        IInterceptor? interceptor = null)
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, configuration) =>
            {
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Auth:FrontendOrigin"] = "https://frontend.example",
                    ["ConnectionStrings:DefaultConnection"] = connectionString
                });
            });
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IHostedService>();
                if (timeProvider is not null)
                {
                    services.RemoveAll<TimeProvider>();
                    services.AddSingleton(timeProvider);
                }

                if (interceptor is not null)
                {
                    services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(interceptor));
                }
            });
        }
    }
}
