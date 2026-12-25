using GymOneFitness.Infrastructure.Outbox;
using GymOneFitness.Users.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GymOneFitness.IntegrationTests.Outbox;

[CollectionDefinition(nameof(OutboxDatabase))]
public sealed class OutboxCollection : ICollectionFixture<OutboxDatabase>;

public sealed class OutboxDatabase : IAsyncLifetime
{
    private readonly PostgresFixture postgres = new();
    public NpgsqlDataSource Owner { get; private set; } = null!;
    public NpgsqlDataSource Worker { get; private set; } = null!;
    public NpgsqlDataSource Api { get; private set; } = null!;
    public string WorkerConnection { get; private set; } = null!;
    public string IdentityConnection { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await postgres.InitializeAsync();
        Owner = NpgsqlDataSource.Create(postgres.ConnectionString);
        await using var context = OutboxDbContext.Create(postgres.ConnectionString);
        await context.Database.MigrateAsync();
        await context.Database.MigrateAsync();
        Assert.Equal(["20261225190942_DurableOutbox"], await context.Database.GetAppliedMigrationsAsync());

        var usersOptions = new DbContextOptionsBuilder<UsersDbContext>();
        UsersPersistenceOptions.Configure(usersOptions, postgres.ConnectionString);
        await using var users = new UsersDbContext(usersOptions.Options);
        await users.Database.MigrateAsync();

        var worker = new NpgsqlConnectionStringBuilder(postgres.ConnectionString)
        {
            Username = "gym_worker",
            Password = Guid.NewGuid().ToString("N")
        };
        var api = new NpgsqlConnectionStringBuilder(postgres.ConnectionString)
        {
            Username = "gym_api",
            Password = Guid.NewGuid().ToString("N")
        };
        await ExecuteAsync("CREATE DATABASE gym_one_identity");
        await ExecuteAsync($"""
            CREATE ROLE gym_worker LOGIN PASSWORD '{worker.Password}';
            CREATE ROLE gym_api LOGIN PASSWORD '{api.Password}';
            REVOKE ALL ON DATABASE gym_one_identity, gym_one_fitness FROM PUBLIC;
            GRANT CONNECT ON DATABASE gym_one_fitness TO gym_worker, gym_api;
            CREATE TABLE public.business_probe (id uuid PRIMARY KEY, event_id uuid);
            CREATE TABLE public.sink (event_id uuid NOT NULL);
            GRANT INSERT, UPDATE (event_id), SELECT (id) ON public.business_probe TO gym_api;
            GRANT INSERT ON public.sink TO gym_worker;
            """);
        await ExecuteAsync(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "outbox-grants.sql")));
        WorkerConnection = worker.ConnectionString;
        Worker = NpgsqlDataSource.Create(WorkerConnection);
        Api = NpgsqlDataSource.Create(api.ConnectionString);
        worker.Database = "gym_one_identity";
        IdentityConnection = worker.ConnectionString;
    }

    public async Task ExecuteAsync(string sql)
    {
        await using var command = Owner.CreateCommand(sql);
        await command.ExecuteNonQueryAsync();
    }

    public async Task DisposeAsync()
    {
        if (Worker is not null) await Worker.DisposeAsync();
        if (Api is not null) await Api.DisposeAsync();
        if (Owner is not null) await Owner.DisposeAsync();
        await postgres.DisposeAsync();
    }
}
