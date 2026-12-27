using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace GymOneFitness.Users.Infrastructure.Persistence;

internal sealed class UsersDesignTimeDbContextFactory : IDesignTimeDbContextFactory<UsersDbContext>
{
    public UsersDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Business");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            connectionString = "Host=localhost;Database=gym_one_fitness";
        }

        var options = new DbContextOptionsBuilder<UsersDbContext>();
        UsersPersistenceOptions.Configure(options, connectionString);
        return new UsersDbContext(options.Options);
    }
}
