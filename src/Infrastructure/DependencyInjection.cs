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
using Infrastructure.Schedules;
using AITravelPlanner.Infrastructure.EventBus;
using eShop.EventBus.Abstractions;
using Infrastructure.BackgroundJobs;
using Application.Abstractions.Messaging;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Quartz;
using AITravelPlanner.Application.Mcp;
using AITravelPlanner.Infrastructure.Mcp;
using AITravelPlanner.Application.Graph1;
using AITravelPlanner.Infrastructure.Graph1;
using AITravelPlanner.Application.Schedules;
using AITravelPlanner.Infrastructure.Schedules;
using AITravelPlanner.Infrastructure.Social;
using AITravelPlanner.Infrastructure.Observability;
using AITravelPlanner.Infrastructure.Storage;
using Application.Abstractions.Storage;

namespace Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructureDependencies(this IServiceCollection services)
    {
        services.AddDataProtection();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<Graph1CommitClock>();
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
            options.AddInterceptors(serviceProvider.GetRequiredService<Graph1CommitClock>());
        });

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IMemberProfileRepository, MemberProfileRepository>();
        services.AddScoped<IPlaceRepository, PlaceRepository>();
        services.AddScoped<IPlaceCatalog, EfPlaceCatalog>();
        services.AddScoped<TravelMatrixReader>();
        services.AddScoped<IPlaceDatasetImporter, PlaceDatasetImporter>();
        services.AddScoped<IGroupService, GroupService>();
        services.AddScoped<IMcpToolService, McpToolService>();
        services.AddScoped<IGraph1ActiveGroupReader, Graph1ActiveGroupReader>();
        services.AddScoped<IGraph1StartingPlaceValidator, Graph1StartingPlaceValidator>();
        services.AddScoped<IGraph1RunCreator, Graph1RunCreator>();
        services.AddScoped<IGraph1RunContextReader, Graph1RunContextReader>();
        services.AddScoped<IGraph1WorkerClaims, Graph1WorkerClaims>();
        services.AddScoped<IGraph1McpGuard, Graph1McpGuard>();
        services.AddScoped<IGraph1ProposalWriter, Graph1ProposalWriter>();
        services.AddScoped<IGraph1CandidateCompletion, Graph1CandidateCompletion>();
        services.AddScoped<IGraph1RunAccess, Graph1RunAccess>();
        services.AddScoped<IGraph1FailureRecorder, Graph1FailureRecorder>();
        services.AddScoped<IGraph1RepairReservations, Graph1RepairReservations>();
        services.AddScoped<IPlacesConfirmedHandoff, Graph1ConfirmedHandoff>();
        services.AddHttpClient("CloudinaryJsonAssetReader", client =>
            client.Timeout = TimeSpan.FromSeconds(15));
        services.AddScoped<CloudinaryJsonAssetStore>();
        services.AddScoped<IJsonAssetStore>(provider => provider.GetRequiredService<CloudinaryJsonAssetStore>());
        services.AddScoped<IJsonAssetReader>(provider => provider.GetRequiredService<CloudinaryJsonAssetStore>());
        services.AddScoped<IGraph1ItineraryDraftReader, Graph1ItineraryDraftReader>();
        services.AddScoped<IScheduleDraftStore, ScheduleDraftStore>();
        services.AddScoped<IGroupPlanStore, GroupPlanStore>();
        services.AddScoped<IScheduleSave, ScheduleSave>();
        services.AddScoped<IScheduleWorkingCopyStore, ScheduleWorkingCopyStore>();
        services.AddScoped<IGraph2ScheduleReader, Graph2ScheduleReader>();
        services.AddScoped<IMomentPosts, MomentPosts>();
        services.AddScoped<IPromotions, Promotions>();
        services.AddScoped<IPostComments, PostComments>();
        services.AddScoped<ISafetyService, SafetyService>();
        services.AddHttpClient<ICompanionMatchScorer, OpenAiCompanionMatchScorer>(client =>
            client.Timeout = TimeSpan.FromSeconds(25));
        services.AddScoped<ICompanionService, CompanionService>();
        services.AddScoped<IProblemReportService, ProblemReportService>();
        services.AddOptions<CloudinaryOptions>().BindConfiguration("Cloudinary");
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
            var recoveryKey = new JobKey(nameof(Graph1RecoveryJob));
            quartz.AddJob<Graph1RecoveryJob>(options => options.WithIdentity(recoveryKey));
            quartz.AddTrigger(options => options
                .ForJob(recoveryKey)
                .WithIdentity($"{recoveryKey.Name}-trigger")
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
