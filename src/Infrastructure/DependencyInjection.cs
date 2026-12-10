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
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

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
