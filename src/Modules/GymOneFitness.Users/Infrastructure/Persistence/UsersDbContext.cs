using GymOneFitness.Users.Domain;
using Microsoft.EntityFrameworkCore;

namespace GymOneFitness.Users.Infrastructure.Persistence;

internal sealed class UsersDbContext(DbContextOptions<UsersDbContext> options) : DbContext(options)
{
    internal DbSet<User> Users => Set<User>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(UsersPersistenceOptions.Schema);
        modelBuilder.ApplyConfiguration(new UserConfiguration());
    }
}
