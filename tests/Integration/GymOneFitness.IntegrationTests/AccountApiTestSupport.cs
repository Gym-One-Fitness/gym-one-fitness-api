using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GymOneFitness.Api;
using GymOneFitness.Infrastructure;
using GymOneFitness.Users.Contracts;
using GymOneFitness.Users.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using Testcontainers.PostgreSql;

namespace GymOneFitness.IntegrationTests;

public sealed class AccountApiFixture : IAsyncLifetime
{
    public const string Issuer = "https://issuer.gymonefitness.test";
    public const string ApiScope = "gym.api";
    public const string ApiAudience = "gym.api";

    private readonly PostgreSqlContainer container = new PostgreSqlBuilder("postgres:18.6-bookworm")
        .WithDatabase("gym_one_fitness")
        .WithUsername("gym_integration")
        .WithPassword(Guid.NewGuid().ToString("N"))
        .Build();

    public string ConnectionString => container.GetConnectionString();

    public RSA SigningKey { get; } = RSA.Create(2048);

    public RSA OtherSigningKey { get; } = RSA.Create(2048);

    public Task InitializeAsync() => container.StartAsync();

    public async Task DisposeAsync()
    {
        SigningKey.Dispose();
        OtherSigningKey.Dispose();
        await container.DisposeAsync();
    }

    public async Task ResetAndSeedAsync()
    {
        await ExecuteSqlAsync("DROP SCHEMA IF EXISTS users CASCADE");
        var options = new DbContextOptionsBuilder<UsersDbContext>();
        UsersPersistenceOptions.Configure(options, ConnectionString);
        await using var context = new UsersDbContext(options.Options);
        await context.Database.MigrateAsync();
        await new UsersSeeder(context).SeedFictionalUserAsync(Issuer);
    }

    public async Task ExecuteSqlAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    public async Task SetUserStatusAsync(string subject, string status)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "UPDATE users.users SET status = @status, version = version + 1 WHERE subject = @subject", connection);
        command.Parameters.AddWithValue("status", status);
        command.Parameters.AddWithValue("subject", subject);
        await command.ExecuteNonQueryAsync();
    }

    public async Task AddUserAsync(Guid id, string subject, string status = UserStatus.Active)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""
            INSERT INTO users.users (id, issuer, subject, status, created_at, updated_at, version)
            VALUES (@id, @issuer, @subject, @status, @timestamp, @timestamp, 1)
            """, connection);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("issuer", Issuer);
        command.Parameters.AddWithValue("subject", subject);
        command.Parameters.AddWithValue("status", status);
        command.Parameters.AddWithValue("timestamp", new DateTimeOffset(2026, 12, 25, 0, 0, 0, TimeSpan.Zero));
        await command.ExecuteNonQueryAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class AccountApiCollection : ICollectionFixture<AccountApiFixture>
{
    public const string Name = "Account API";
}

internal sealed class AccountApiTestHost : IAsyncDisposable
{
    private readonly StringWriter emittedLogs = new();
    private readonly HttpClient client;

    public AccountApiTestHost(
        AccountApiFixture fixture,
        string? connectionString = null,
        string issuer = AccountApiFixture.Issuer,
        string apiScope = AccountApiFixture.ApiScope,
        string apiAudience = AccountApiFixture.ApiAudience)
    {
        Clock = new TestTimeProvider(new DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.Zero));
        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Gym:TimeZone"] = "Europe/London",
                    ["ConnectionStrings:Business"] = connectionString ?? fixture.ConnectionString,
                    ["Auth:Issuer"] = issuer,
                    ["Auth:ApiScope"] = apiScope,
                    ["Auth:ApiAudience"] = apiAudience
                }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(Clock);
                services.AddSingleton<ILoggerProvider>(
                    new RedactedStructuredConsoleLoggerProvider(emittedLogs, Clock));
                services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
                {
                    options.Authority = null;
                    options.MetadataAddress = string.Empty;
                    options.ConfigurationManager = null;
                    var key = new RsaSecurityKey(fixture.SigningKey) { KeyId = "fictional-test-key" };
                    options.Configuration = new OpenIdConnectConfiguration { Issuer = issuer };
                    options.Configuration.SigningKeys.Add(key);
                    options.TokenValidationParameters.IssuerSigningKey = key;
                });
            });
        });
        client = Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("http://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = false
        });
    }

    public TestTimeProvider Clock { get; }

    public WebApplicationFactory<Program> Factory { get; }

    public string EmittedLogs => emittedLogs.ToString();

    public HttpClient Client => client;

    public async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        string? authorization = null,
        HttpContent? content = null)
    {
        using var request = new HttpRequestMessage(method, path) { Content = content };
        if (authorization is not null)
        {
            request.Headers.TryAddWithoutValidation("Authorization", authorization);
        }

        return await client.SendAsync(request);
    }

    public async ValueTask DisposeAsync()
    {
        client.Dispose();
        await Factory.DisposeAsync();
    }
}

internal static class AccountApiTokens
{
    public static string Create(
        AccountApiFixture fixture,
        DateTimeOffset now,
        string? issuer = null,
        string? audience = null,
        string? subject = FictionalUserSeed.Subject,
        string? scope = AccountApiFixture.ApiScope,
        string? role = "Customer",
        TimeSpan? lifetime = null,
        DateTimeOffset? notBefore = null,
        RSA? signingKey = null,
        bool arrayScope = false,
        string? keyId = "fictional-test-key",
        string? clientId = "gym-mobile",
        IReadOnlyDictionary<string, string>? additionalClaims = null)
    {
        var claims = new Dictionary<string, object>();
        if (subject is not null)
        {
            claims["sub"] = subject;
        }

        if (role is not null)
        {
            claims["role"] = role;
        }

        if (clientId is not null)
        {
            claims["client_id"] = clientId;
        }

        if (scope is not null)
        {
            claims["scope"] = arrayScope
                ? scope.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                : scope;
        }

        if (additionalClaims is not null)
        {
            foreach (var (key, value) in additionalClaims)
            {
                claims[key] = value;
            }
        }

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = issuer ?? AccountApiFixture.Issuer,
            Audience = audience ?? AccountApiFixture.ApiAudience,
            Claims = claims,
            NotBefore = (notBefore ?? now.AddMinutes(-1)).UtcDateTime,
            IssuedAt = now.UtcDateTime,
            Expires = now.Add(lifetime ?? TimeSpan.FromMinutes(15)).UtcDateTime,
            SigningCredentials = new SigningCredentials(
                new RsaSecurityKey(signingKey ?? fixture.SigningKey) { KeyId = keyId },
                SecurityAlgorithms.RsaSha256)
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    public static string CreateWithoutExpiration(AccountApiFixture fixture, DateTimeOffset now)
    {
        var header = new Dictionary<string, object?>
        {
            ["alg"] = "RS256",
            ["kid"] = "fictional-test-key",
            ["typ"] = "JWT"
        };
        var payload = new Dictionary<string, object?>
        {
            ["iss"] = AccountApiFixture.Issuer,
            ["aud"] = AccountApiFixture.ApiAudience,
            ["sub"] = FictionalUserSeed.Subject,
            ["role"] = "Customer",
            ["scope"] = AccountApiFixture.ApiScope,
            ["iat"] = now.ToUnixTimeSeconds(),
            ["nbf"] = now.AddMinutes(-1).ToUnixTimeSeconds()
        };
        var signingInput = Base64UrlEncode(JsonSerializer.Serialize(header))
            + "."
            + Base64UrlEncode(JsonSerializer.Serialize(payload));
        var signature = fixture.SigningKey.SignData(
            Encoding.ASCII.GetBytes(signingInput), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return signingInput + "." + Base64UrlEncode(signature);
    }

    public static string CreateUnsigned(DateTimeOffset now, string? subject = null, string? scope = "gym.api")
    {
        var payload = new Dictionary<string, object?>
        {
            ["iss"] = AccountApiFixture.Issuer,
            ["aud"] = AccountApiFixture.ApiAudience,
            ["sub"] = subject ?? FictionalUserSeed.Subject,
            ["role"] = "Customer",
            ["scope"] = scope,
            ["nbf"] = now.AddMinutes(-1).ToUnixTimeSeconds(),
            ["iat"] = now.ToUnixTimeSeconds(),
            ["exp"] = now.AddMinutes(15).ToUnixTimeSeconds()
        };
        return Base64UrlEncode("{\"alg\":\"none\",\"typ\":\"JWT\"}") + "."
            + Base64UrlEncode(JsonSerializer.Serialize(payload)) + ".";
    }

    private static string Base64UrlEncode(string value) =>
        Base64UrlEncode(Encoding.UTF8.GetBytes(value));

    private static string Base64UrlEncode(byte[] value) =>
        Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
