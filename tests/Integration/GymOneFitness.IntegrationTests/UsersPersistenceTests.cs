using GymOneFitness.Users.Contracts;
using GymOneFitness.Users.Domain;
using GymOneFitness.Users.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

namespace GymOneFitness.IntegrationTests;

public sealed class UsersPersistenceTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    private const string MigrationId = "20261224153415_InitialCreate";

    [Fact]
    public async Task CleanInstallAppliesOwnedMigrationAndSeedsOneStableMapping()
    {
        await DropUsersSchemaAsync();
        await using var context = CreateContext();

        await context.Database.MigrateAsync();
        await context.Database.MigrateAsync();

        Assert.Equal([MigrationId], await context.Database.GetAppliedMigrationsAsync());
        Assert.Equal(
            ["__ef_migrations_history", "users"],
            await TableNamesAsync("users"));

        var seeder = new UsersSeeder(context);
        await seeder.SeedFictionalUserAsync();
        await seeder.SeedFictionalUserAsync();

        var users = await context.Users.AsNoTracking().ToListAsync();
        var user = Assert.Single(users);
        Assert.Equal(FictionalUserSeed.AccountId, user.Id);
        Assert.Equal(FictionalUserSeed.Issuer, user.Issuer);
        Assert.Equal(FictionalUserSeed.Subject, user.Subject);
        Assert.Equal(UserStatus.Active, user.Status);
        Assert.Equal(UsersSeeder.SeedTimestamp, user.CreatedAt);
        Assert.Equal(UsersSeeder.SeedTimestamp, user.UpdatedAt);
        Assert.Equal(1, user.Version);
    }

    [Fact]
    public async Task RepeatSeedPreservesExistingMappingWithoutDuplicates()
    {
        await DropUsersSchemaAsync();
        await using var context = CreateContext();
        await context.Database.MigrateAsync();
        var seeder = new UsersSeeder(context);
        await seeder.SeedFictionalUserAsync();

        await context.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE users.users
            SET status = {UserStatus.Suspended}, updated_at = {UsersSeeder.SeedTimestamp.AddHours(1)}, version = 2
            WHERE id = {FictionalUserSeed.AccountId}
            """);
        await seeder.SeedFictionalUserAsync();

        var user = Assert.Single(await context.Users.AsNoTracking().ToListAsync());
        Assert.Equal(FictionalUserSeed.AccountId, user.Id);
        Assert.Equal(FictionalUserSeed.Issuer, user.Issuer);
        Assert.Equal(FictionalUserSeed.Subject, user.Subject);
        Assert.Equal(UserStatus.Suspended, user.Status);
        Assert.Equal(2, user.Version);
        Assert.Equal(UsersSeeder.SeedTimestamp.AddHours(1), user.UpdatedAt);
    }

    [Fact]
    public async Task FailedWriteRollsBackWithoutLeavingPartialRows()
    {
        await DropUsersSchemaAsync();
        await using var context = CreateContext();
        await context.Database.MigrateAsync();
        var seeder = new UsersSeeder(context);
        await seeder.SeedFictionalUserAsync();
        var otherId = Guid.Parse("01a27100-0000-7000-8000-000000000002");
        var timestamp = UsersSeeder.SeedTimestamp;

        await using (var transaction = await context.Database.BeginTransactionAsync())
        {
            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO users.users (id, issuer, subject, status, created_at, updated_at, version)
                VALUES ({otherId}, {FictionalUserSeed.Issuer}, {"fictional-other-subject"}, {UserStatus.Active}, {timestamp}, {timestamp}, 1)
                """);
            var error = await Assert.ThrowsAsync<PostgresException>(() =>
                context.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO users.users (id, issuer, subject, status, created_at, updated_at, version)
                    VALUES ({Guid.NewGuid()}, {FictionalUserSeed.Issuer}, {FictionalUserSeed.Subject}, {UserStatus.Active}, {timestamp}, {timestamp}, 1)
                    """));
            Assert.Equal(PostgresErrorCodes.UniqueViolation, error.SqlState);
            await transaction.RollbackAsync();
        }

        var user = Assert.Single(await context.Users.AsNoTracking().ToListAsync());
        Assert.Equal(FictionalUserSeed.AccountId, user.Id);
        Assert.Equal(UsersSeeder.SeedTimestamp, user.UpdatedAt);
        Assert.Equal(1, user.Version);
    }

    private UsersDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<UsersDbContext>();
        UsersPersistenceOptions.Configure(options, fixture.ConnectionString);
        return new UsersDbContext(options.Options);
    }

    private async Task DropUsersSchemaAsync()
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("DROP SCHEMA IF EXISTS users CASCADE", connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<string[]> TableNamesAsync(string schema)
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""
            SELECT table_name
            FROM information_schema.tables
            WHERE table_schema = @schema
            ORDER BY table_name
            """, connection);
        command.Parameters.AddWithValue("schema", schema);
        var tables = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            tables.Add(reader.GetString(0));
        }

        return tables.ToArray();
    }
}

public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer container = new PostgreSqlBuilder("postgres:18.6-bookworm")
        .WithDatabase("gym_one_fitness")
        .WithUsername("gym_integration")
        .WithPassword(Guid.NewGuid().ToString("N"))
        .Build();

    public string ConnectionString => container.GetConnectionString();

    public Task InitializeAsync() => container.StartAsync();

    public Task DisposeAsync() => container.DisposeAsync().AsTask();
}
