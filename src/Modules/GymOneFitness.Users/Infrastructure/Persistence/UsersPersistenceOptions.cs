using Microsoft.EntityFrameworkCore;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace GymOneFitness.Users.Infrastructure.Persistence;

internal static class UsersPersistenceOptions
{
    public const string Schema = "users";

    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public static void Configure(NpgsqlDbContextOptionsBuilder npgsql) =>
        npgsql.MigrationsHistoryTable(MigrationsHistoryTable, Schema);

    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, Configure);
}
