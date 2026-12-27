using Duende.IdentityServer.EntityFramework.DbContexts;
using Duende.IdentityServer.EntityFramework.Options;
using GymOneFitness.IdentityServer.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace GymOneFitness.IdentityServer.Data;

internal static class IdentityPersistence
{
    public const string IdentitySchema = "identity";

    public const string OperationalSchema = "operational";

    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public static void ConfigureIdentity(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql =>
        {
            npgsql.MigrationsAssembly(typeof(IdentityPersistence).Assembly.GetName().Name);
            npgsql.MigrationsHistoryTable(MigrationsHistoryTable, IdentitySchema);
        });

    public static string ResolveDesignTimeConnectionString()
    {
        var configured = Environment.GetEnvironmentVariable("ConnectionStrings__Identity");
        return string.IsNullOrWhiteSpace(configured)
            ? "Host=localhost;Database=gym_one_identity"
            : configured;
    }

    public static void ConfigureOperational(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql =>
        {
            npgsql.MigrationsAssembly(typeof(IdentityPersistence).Assembly.GetName().Name);
            npgsql.MigrationsHistoryTable(MigrationsHistoryTable, OperationalSchema);
        });
}

internal sealed class IdentityDatabaseContext(DbContextOptions<IdentityDatabaseContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole, string>(options)
{
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasDefaultSchema(IdentityPersistence.IdentitySchema);
    }
}

internal sealed class OperationalDatabaseContext(
    DbContextOptions<OperationalDatabaseContext> options, OperationalStoreOptions storeOptions)
    : PersistedGrantDbContext<OperationalDatabaseContext>(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        StoreOptions = storeOptions;
        base.OnModelCreating(modelBuilder);
    }
}

internal sealed class IdentityDesignTimeDbContextFactory : IDesignTimeDbContextFactory<IdentityDatabaseContext>
{
    public IdentityDatabaseContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<IdentityDatabaseContext>();
        IdentityPersistence.ConfigureIdentity(options, IdentityPersistence.ResolveDesignTimeConnectionString());
        return new IdentityDatabaseContext(options.Options);
    }
}

internal sealed class OperationalDesignTimeDbContextFactory : IDesignTimeDbContextFactory<OperationalDatabaseContext>
{
    public OperationalDatabaseContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<OperationalDatabaseContext>();
        IdentityPersistence.ConfigureOperational(options, IdentityPersistence.ResolveDesignTimeConnectionString());
        var storeOptions = new OperationalStoreOptions { DefaultSchema = IdentityPersistence.OperationalSchema };
        return new OperationalDatabaseContext(options.Options, storeOptions);
    }
}
