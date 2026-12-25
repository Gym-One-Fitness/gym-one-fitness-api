using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace GymOneFitness.Infrastructure.Outbox;

// EF owns the migration history. The writer and dispatcher use transactional Npgsql commands.
internal sealed class OutboxDbContext(DbContextOptions<OutboxDbContext> options) : DbContext(options)
{
    public static OutboxDbContext Create(string connectionString) =>
        new(new DbContextOptionsBuilder<OutboxDbContext>()
            .UseNpgsql(connectionString, postgres =>
                postgres.MigrationsHistoryTable("__ef_migrations_history", "infrastructure"))
            .Options);
}

internal sealed class OutboxDesignTimeFactory : IDesignTimeDbContextFactory<OutboxDbContext>
{
    public OutboxDbContext CreateDbContext(string[] args) =>
        OutboxDbContext.Create(Environment.GetEnvironmentVariable("ConnectionStrings__Business")
            ?? "Host=localhost;Database=gym_one_fitness");
}
