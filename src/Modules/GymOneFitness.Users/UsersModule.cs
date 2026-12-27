using GymOneFitness.Users.Contracts;
using GymOneFitness.Users.Features.GetCurrentAccount;
using GymOneFitness.Users.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GymOneFitness.Users;

public static class UsersModule
{
    public static IServiceCollection AddUsers(this IServiceCollection services, string? connectionString)
    {
        services.AddDbContext<UsersDbContext>(options =>
        {
            if (!string.IsNullOrWhiteSpace(connectionString))
            {
                UsersPersistenceOptions.Configure(options, connectionString);
            }
        });
        return AddUsersServices(services);
    }

    public static IServiceCollection AddUsers(
        this IServiceCollection services, IConfiguration configuration, string connectionStringName)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionStringName);
        services.AddDbContext<UsersDbContext>((_, options) =>
        {
            var connectionString = configuration.GetConnectionString(connectionStringName);
            if (!string.IsNullOrWhiteSpace(connectionString))
            {
                UsersPersistenceOptions.Configure(options, connectionString);
            }
        });
        return AddUsersServices(services);
    }

    private static IServiceCollection AddUsersServices(IServiceCollection services)
    {
        services.AddScoped<IUsersSeeder, UsersSeeder>();
        services.AddScoped<IGetCurrentAccount, GetCurrentAccountHandler>();
        return services;
    }
}
