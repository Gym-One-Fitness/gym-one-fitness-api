using Duende.IdentityServer.EntityFramework.Options;
using GymOneFitness.IdentityServer;
using GymOneFitness.IdentityServer.Configuration;
using GymOneFitness.IdentityServer.Data;
using GymOneFitness.IdentityServer.Identity;
using GymOneFitness.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Testcontainers.PostgreSql;

namespace GymOneFitness.IntegrationTests;

public sealed class IdentityPersistenceTests(IdentityServerPostgresFixture fixture)
    : IClassFixture<IdentityServerPostgresFixture>
{
    internal const string SeedPassword = "fictional-seed-password-123";

    [Fact]
    public async Task CleanAndRepeatedMigrationsCreateIdentityAndOperationalSchemasWithoutBusinessTables()
    {
        await fixture.ResetAsync();
        await fixture.MigrateAsync();
        await fixture.MigrateAsync();

        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""
            SELECT table_schema, table_name
            FROM information_schema.tables
            WHERE table_schema NOT IN ('pg_catalog', 'information_schema')
            ORDER BY table_schema, table_name
            """, connection);
        var tables = new List<(string Schema, string Table)>();
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                tables.Add((reader.GetString(0), reader.GetString(1)));
            }
        }

        var schemas = tables.Select(row => row.Schema).Distinct().ToArray();
        Assert.Equal(["identity", "operational"], schemas);
        Assert.DoesNotContain(tables, row => row.Schema == "users");
        Assert.Contains(tables, row => row == ("identity", "AspNetUsers"));
        Assert.Contains(tables, row => row == ("identity", "AspNetRoles"));
        Assert.Contains(tables, row => row == ("identity", "__ef_migrations_history"));
        Assert.Contains(tables, row => row == ("operational", "PersistedGrants"));
        Assert.Contains(tables, row => row == ("operational", "__ef_migrations_history"));

        var identityOptions = new DbContextOptionsBuilder<IdentityDatabaseContext>();
        IdentityPersistence.ConfigureIdentity(identityOptions, fixture.ConnectionString);
        await using var identityDb = new IdentityDatabaseContext(identityOptions.Options);
        Assert.Equal(["20261224174043_InitialIdentity"], await identityDb.Database.GetAppliedMigrationsAsync());

        var operationalOptions = new DbContextOptionsBuilder<OperationalDatabaseContext>();
        IdentityPersistence.ConfigureOperational(operationalOptions, fixture.ConnectionString);
        await using var operationalDb = new OperationalDatabaseContext(
            operationalOptions.Options,
            new OperationalStoreOptions { DefaultSchema = IdentityPersistence.OperationalSchema });
        Assert.Equal(["20261224174044_InitialOperational"], await operationalDb.Database.GetAppliedMigrationsAsync());
    }

    [Fact]
    public async Task SeedCreatesOneVerifiedCustomerWithOnlyCustomerRoleAndConfiguredIssuerMapping()
    {
        await fixture.ResetAsync();
        await fixture.MigrateAsync();
        var settings = IdentityServerTestSettings.Create(issuer: "https://issuer.gymonefitness.test");
        await using var host = new IdentityTestHost(fixture, settings);
        using var client = host.Factory.CreateClient();

        using var scope = host.Factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var user = await userManager.FindByIdAsync(IdentitySeeder.Subject);
        Assert.NotNull(user);
        Assert.Equal(IdentitySeeder.Subject, user.UserName);
        Assert.Equal(IdentitySeeder.FictionalEmail, user.Email);
        Assert.True(user.EmailConfirmed);
        Assert.True(await userManager.CheckPasswordAsync(user, settings.SeedPassword));
        Assert.Equal([IdentitySeeder.CustomerRole], await userManager.GetRolesAsync(user));
        Assert.Equal(1, await userManager.Users.CountAsync());
        Assert.Equal([IdentitySeeder.CustomerRole], await roleManager.Roles.Select(role => role.Name).ToListAsync());

        var usersOptions = new DbContextOptionsBuilder<GymOneFitness.Users.Infrastructure.Persistence.UsersDbContext>();
        GymOneFitness.Users.Infrastructure.Persistence.UsersPersistenceOptions.Configure(
            usersOptions, fixture.BusinessConnectionString);
        await using (var businessDb = new GymOneFitness.Users.Infrastructure.Persistence.UsersDbContext(usersOptions.Options))
        {
            await businessDb.Database.MigrateAsync();
            await new GymOneFitness.Users.Infrastructure.Persistence.UsersSeeder(businessDb)
                .SeedFictionalUserAsync(settings.Issuer);
            var mapped = await businessDb.Users.SingleAsync(
                candidate => candidate.Issuer == settings.Issuer
                    && candidate.Subject == GymOneFitness.Users.Contracts.FictionalUserSeed.Subject);
            Assert.Equal(GymOneFitness.Users.Contracts.FictionalUserSeed.AccountId, mapped.Id);
            Assert.Equal(GymOneFitness.Users.Contracts.FictionalUserSeed.Subject, user.Id);
        }

        var discovery = await client.GetAsync("/.well-known/openid-configuration");
        discovery.EnsureSuccessStatusCode();
        var discoveryJson = await discovery.Content.ReadAsStringAsync();
        Assert.Contains("\"issuer\":\"https://issuer.gymonefitness.test\"", discoveryJson);
    }

    [Fact]
    public async Task SeedIsDisabledByDefault()
    {
        await fixture.ResetAsync();
        await fixture.MigrateAsync();
        await using var host = new IdentityTestHost(fixture, IdentityServerTestSettings.Create(seedEnabled: false));
        using var client = host.Factory.CreateClient();
        using var scope = host.Factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Equal(0, await userManager.Users.CountAsync());
    }

    [Fact]
    public async Task SeedRerunPreservesExistingUserAndFailedWriteRollsBackWithoutPartialRecords()
    {
        await fixture.ResetAsync();
        await fixture.MigrateAsync();
        await using var host = new IdentityTestHost(fixture, IdentityServerTestSettings.Create(seedEnabled: false));
        using var client = host.Factory.CreateClient();
        using var scope = host.Factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<IdentityDatabaseContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var environment = scope.ServiceProvider.GetRequiredService<IHostEnvironment>();
        var seedOptions = Options.Create(new IdentitySeedOptions
        {
            Enabled = true,
            Password = IdentityPersistenceTests.SeedPassword
        });

        var failingSeeder = new IdentitySeeder(
            dbContext, userManager, roleManager, environment, seedOptions,
            _ => throw new InvalidOperationException("Fictional write failure."));
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => failingSeeder.SeedAsync());
        Assert.Equal("Fictional write failure.", failure.Message);
        Assert.Equal(0, await userManager.Users.CountAsync());
        Assert.Equal(0, await roleManager.Roles.CountAsync());

        var production = new IdentitySeeder(
            dbContext,
            userManager,
            roleManager,
            new ProductionEnvironment(),
            seedOptions);
        var productionFailure = await Assert.ThrowsAsync<InvalidOperationException>(() => production.SeedAsync());
        Assert.Equal("Seeding is disabled in Production.", productionFailure.Message);
        Assert.Equal(0, await userManager.Users.CountAsync());

        var shortPassword = new IdentitySeeder(
            dbContext, userManager, roleManager, environment,
            Options.Create(new IdentitySeedOptions { Enabled = true, Password = "too-short" }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => shortPassword.SeedAsync());
        Assert.Equal(0, await userManager.Users.CountAsync());

        var seeder = new IdentitySeeder(dbContext, userManager, roleManager, environment, seedOptions);
        await seeder.SeedAsync();
        await seeder.SeedAsync();
        var user = Assert.Single(await userManager.Users.ToListAsync());
        Assert.Equal(IdentitySeeder.Subject, user.Id);
        Assert.Equal(1, await roleManager.Roles.CountAsync());

        var changedPassword = "changed-fictional-password-456";
        var resetToken = await userManager.GeneratePasswordResetTokenAsync(user);
        var reset = await userManager.ResetPasswordAsync(user, resetToken, changedPassword);
        Assert.True(reset.Succeeded);
        await seeder.SeedAsync();
        var preserved = Assert.Single(await userManager.Users.ToListAsync());
        Assert.Equal(IdentitySeeder.Subject, preserved.Id);
        Assert.True(await userManager.CheckPasswordAsync(preserved, changedPassword));
        Assert.False(await userManager.CheckPasswordAsync(preserved, IdentityPersistenceTests.SeedPassword));
    }

    private sealed class ProductionEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "GymOneFitness.IdentityServer.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}

public sealed class IdentityServerPostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer container = new PostgreSqlBuilder("postgres:18.6-bookworm")
        .WithDatabase("gym_one_identity")
        .WithUsername("gym_identity")
        .WithPassword(Guid.NewGuid().ToString("N"))
        .Build();

    public string ConnectionString => container.GetConnectionString();

    public string BusinessConnectionString => new NpgsqlConnectionStringBuilder(ConnectionString)
    {
        Database = "gym_one_fitness"
    }.ConnectionString;

    public async Task InitializeAsync()
    {
        await container.StartAsync();
        await using var admin = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(ConnectionString)
        {
            Database = "postgres"
        }.ConnectionString);
        await admin.OpenAsync();
        await using var create = new NpgsqlCommand("CREATE DATABASE gym_one_fitness", admin);
        await create.ExecuteNonQueryAsync();
    }

    public Task DisposeAsync() => container.DisposeAsync().AsTask();

    public async Task ResetAsync()
    {
        await using (var connection = new NpgsqlConnection(ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(
                "DROP SCHEMA IF EXISTS identity CASCADE; DROP SCHEMA IF EXISTS operational CASCADE;", connection);
            await command.ExecuteNonQueryAsync();
        }

        await using (var connection = new NpgsqlConnection(BusinessConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand("DROP SCHEMA IF EXISTS users CASCADE;", connection);
            await command.ExecuteNonQueryAsync();
        }
    }

    public async Task MigrateAsync()
    {
        var identityOptions = new DbContextOptionsBuilder<IdentityDatabaseContext>();
        IdentityPersistence.ConfigureIdentity(identityOptions, ConnectionString);
        await using (var identityDb = new IdentityDatabaseContext(identityOptions.Options))
        {
            await identityDb.Database.MigrateAsync();
        }

        var operationalOptions = new DbContextOptionsBuilder<OperationalDatabaseContext>();
        IdentityPersistence.ConfigureOperational(operationalOptions, ConnectionString);
        await using var operationalDb = new OperationalDatabaseContext(
            operationalOptions.Options,
            new OperationalStoreOptions { DefaultSchema = IdentityPersistence.OperationalSchema });
        await operationalDb.Database.MigrateAsync();
    }
}

internal sealed class IdentityServerTestSettings
{
    public string Environment { get; init; } = "Development";
    public string Issuer { get; init; } = "https://issuer.gymonefitness.test";
    public string WebClientSecret { get; init; } = "fictional-web-client-secret-12345";
    public bool SeedEnabled { get; init; } = true;
    public string SeedPassword { get; init; } = IdentityPersistenceTests.SeedPassword;
    public string MobileClientId { get; init; } = "gym-mobile";
    public string WebClientId { get; init; } = "gym-web";
    public string MobileRedirectUri { get; init; } = "gymonefitness://oidc/callback";
    public string MobilePostLogoutRedirectUri { get; init; } = "gymonefitness://oidc/signed-out";
    public string WebRedirectUri { get; init; } = "http://localhost:3000/oidc/callback";
    public string WebPostLogoutRedirectUri { get; init; } = "http://localhost:3000/signed-out";
    public string? SigningCertificatePath { get; init; }
    public string? SigningCertificatePassword { get; init; }
    public string? DataProtectionKeysPath { get; init; }

    public static IdentityServerTestSettings Create(
        string? issuer = null, string? environment = null, bool? seedEnabled = null, string? seedPassword = null) =>
        new()
        {
            Issuer = issuer ?? "https://issuer.gymonefitness.test",
            Environment = environment ?? "Development",
            SeedEnabled = seedEnabled ?? true,
            SeedPassword = seedPassword ?? IdentityPersistenceTests.SeedPassword
        };
}

internal sealed class IdentityTestHost : IAsyncDisposable
{
    private readonly StringWriter emittedLogs = new();

    public IdentityTestHost(IdentityServerPostgresFixture fixture, IdentityServerTestSettings settings)
    {
        Clock = new TestTimeProvider(new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero));
        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(settings.Environment);
            builder.ConfigureAppConfiguration((_, config) =>
            {
                var values = new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Identity"] = fixture.ConnectionString,
                    ["Auth:Issuer"] = settings.Issuer,
                    ["Auth:ApiScope"] = "gym.api",
                    ["Auth:ApiAudience"] = "gym.api",
                    ["Auth:WebClientSecret"] = settings.WebClientSecret,
                    ["Auth:Mobile:ClientId"] = settings.MobileClientId,
                    ["Auth:Mobile:RedirectUris:0"] = settings.MobileRedirectUri,
                    ["Auth:Mobile:PostLogoutRedirectUris:0"] = settings.MobilePostLogoutRedirectUri,
                    ["Auth:Web:ClientId"] = settings.WebClientId,
                    ["Auth:Web:RedirectUris:0"] = settings.WebRedirectUri,
                    ["Auth:Web:PostLogoutRedirectUris:0"] = settings.WebPostLogoutRedirectUri,
                    ["Seed:Enabled"] = settings.SeedEnabled ? "true" : "false",
                    ["Seed:Password"] = settings.SeedPassword
                };
                if (settings.SigningCertificatePath is not null)
                {
                    values["Auth:SigningCertificatePath"] = settings.SigningCertificatePath;
                    values["Auth:SigningCertificatePassword"] = settings.SigningCertificatePassword;
                }
                else if (settings.Environment == "Production")
                {
                    values["Auth:SigningCertificatePath"] = "/nonexistent/fictional-signing.pfx";
                }

                if (settings.DataProtectionKeysPath is not null)
                {
                    values["Auth:DataProtectionKeysPath"] = settings.DataProtectionKeysPath;
                }

                config.AddInMemoryCollection(values);
            });
            if (settings.SigningCertificatePath is not null)
            {
                builder.UseSetting("Auth:SigningCertificatePath", settings.SigningCertificatePath);
                builder.UseSetting("Auth:SigningCertificatePassword", settings.SigningCertificatePassword);
            }
            if (settings.DataProtectionKeysPath is not null)
            {
                builder.UseSetting("Auth:DataProtectionKeysPath", settings.DataProtectionKeysPath);
            }

            builder.ConfigureServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(Clock);
                services.AddSingleton<ILoggerProvider>(
                    new RedactedStructuredConsoleLoggerProvider(emittedLogs, Clock));
            });
        });
    }

    public TestTimeProvider Clock { get; }

    public string EmittedLogs => emittedLogs.ToString();

    public WebApplicationFactory<Program> Factory { get; }

    public async ValueTask DisposeAsync()
    {
        await Factory.DisposeAsync();
    }
}

internal sealed class TestTimeProvider(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset current = now;

    public override DateTimeOffset GetUtcNow() => current;

    public void Advance(TimeSpan duration) => current = current.Add(duration);
}
