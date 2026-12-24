using GymOneFitness.Users.Contracts;
using GymOneFitness.Users.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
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
        services.AddScoped<IUsersSeeder, UsersSeeder>();
        return services;
    }
}
