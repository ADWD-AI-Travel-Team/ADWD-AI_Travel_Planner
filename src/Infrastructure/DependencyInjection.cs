using Application.Abstractions;
using Domain.Entities;
using AITravelPlanner.Application.Abstractions.Repositories;
using AITravelPlanner.Application.Me;
using Infrastructure.Persistence.Contexts;
using Infrastructure.Persistence.Repositories;
using AITravelPlanner.Application.Places;
using AITravelPlanner.Application.Groups;
using AITravelPlanner.Infrastructure.Groups;
using AITravelPlanner.Infrastructure.Places;
using AITravelPlanner.Infrastructure.EventBus;
using eShop.EventBus.Abstractions;
using Infrastructure.BackgroundJobs;
using Application.Abstractions.Messaging;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Quartz;
using AITravelPlanner.Application.Mcp;
using AITravelPlanner.Infrastructure.Mcp;
using AITravelPlanner.Application.Graph1;
using AITravelPlanner.Infrastructure.Graph1;

namespace Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructureDependencies(this IServiceCollection services)
    {
        services.AddDataProtection();
        services.AddDbContext<AppDbContext>((serviceProvider, options) =>
        {
            var configuration = serviceProvider.GetRequiredService<IConfiguration>();
            var connectionString = configuration.GetConnectionString("DefaultConnection");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    "The 'DefaultConnection' connection string is not configured.");
            }

            options.UseNpgsql(connectionString);
        });

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IMemberProfileRepository, MemberProfileRepository>();
        services.AddScoped<IPlaceRepository, PlaceRepository>();
        services.AddScoped<IPlaceCatalog, EfPlaceCatalog>();
        services.AddScoped<IPlaceDatasetImporter, PlaceDatasetImporter>();
        services.AddScoped<IGroupService, GroupService>();
        services.AddScoped<IMcpToolService, McpToolService>();
        services.AddScoped<IGraph1ActiveGroupReader, Graph1ActiveGroupReader>();
        services.AddOptions<RabbitMqOptions>().BindConfiguration("RabbitMQ");
        services.AddSingleton<IEventBus, RabbitMqEventBus>();
        services.AddScoped<IIntegrationEventPublisher, IntegrationEventPublisher>();
        services.AddHostedService<RabbitMqIntegrationEventConsumer>();
        services.AddQuartz(quartz =>
        {
            var jobKey = new JobKey(nameof(OutboxProcessingBackgroundService));
            quartz.AddJob<OutboxProcessingBackgroundService>(options =>
                options.WithIdentity(jobKey));
            quartz.AddTrigger(options => options
                .ForJob(jobKey)
                .WithIdentity($"{jobKey.Name}-trigger")
                .StartNow()
                .WithSimpleSchedule(schedule => schedule
                    .WithInterval(TimeSpan.FromSeconds(5))
                    .RepeatForever()));
        });
        services.AddQuartzHostedService(options => options.WaitForJobsToComplete = true);

        services.AddIdentityCore<User>(options =>
            {
                options.Password.RequiredLength = 12;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<AppDbContext>();

        return services;
    }
}
