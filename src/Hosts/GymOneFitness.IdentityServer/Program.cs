using System.Security.Cryptography.X509Certificates;
using Duende.IdentityServer.Configuration;
using Duende.IdentityServer.Services;
using Duende.IdentityServer.Stores;
using Duende.IdentityServer.Stores.Serialization;
using Duende.IdentityServer.Validation;
using GymOneFitness.IdentityServer.Configuration;
using GymOneFitness.IdentityServer.Data;
using GymOneFitness.IdentityServer.Identity;
using GymOneFitness.Infrastructure;
using GymOneFitness.Presentation;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace GymOneFitness.IdentityServer;

public sealed class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        var secureCookies = !builder.Environment.IsDevelopment();
        var webClientSecretFile = builder.Configuration["Auth:WebClientSecretFile"];
        if (!string.IsNullOrWhiteSpace(webClientSecretFile))
        {
            if (!File.Exists(webClientSecretFile))
            {
                throw new InvalidOperationException("Auth:WebClientSecretFile does not exist.");
            }

            builder.Configuration["Auth:WebClientSecret"] = File.ReadAllText(webClientSecretFile).Trim();
        }

        builder.Logging.AddRedactedStructuredLogging();
        var signingCertificate = builder.Environment.IsDevelopment()
            ? null
            : LoadSigningCertificate(builder.Configuration);
        var dataProtection = builder.Services
            .AddDataProtection()
            .SetApplicationName("GymOneFitness.IdentityServer");
        var dataProtectionKeysPath = builder.Configuration["Auth:DataProtectionKeysPath"];
        if (!string.IsNullOrWhiteSpace(dataProtectionKeysPath))
        {
            dataProtection.PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysPath));
            if (signingCertificate is not null)
            {
                dataProtection.ProtectKeysWithCertificate(signingCertificate);
            }
        }

        builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
        builder.Services.AddSingleton<IValidateOptions<IdentityAuthorityOptions>, IdentityAuthorityOptionsValidator>();
        builder.Services.AddSingleton<IValidateOptions<IdentitySeedOptions>, IdentitySeedOptionsValidator>();
        builder.Services.AddOptions<IdentityAuthorityOptions>()
            .Bind(builder.Configuration.GetSection(IdentityAuthorityOptions.SectionName))
            .ValidateOnStart();
        builder.Services.AddOptions<IdentitySeedOptions>()
            .Bind(builder.Configuration.GetSection(IdentitySeedOptions.SectionName))
            .ValidateOnStart();

        builder.Services.AddDbContext<IdentityDatabaseContext>(options =>
        {
            var connectionString = builder.Configuration.GetConnectionString("Identity");
            if (!string.IsNullOrWhiteSpace(connectionString))
            {
                IdentityPersistence.ConfigureIdentity(options, connectionString);
            }
        });
        builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
            {
                options.Password.RequiredLength = 15;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequiredUniqueChars = 1;
            })
            .AddEntityFrameworkStores<IdentityDatabaseContext>()
            .AddDefaultTokenProviders();

        var identityServer = builder.Services.AddIdentityServer(options =>
        {
            options.KeyManagement.Enabled = false;
            options.PersistentGrants.DeleteOneTimeOnlyRefreshTokensOnUse = false;
            options.Authentication.CookieSameSiteMode = secureCookies ? SameSiteMode.None : SameSiteMode.Lax;
            options.Authentication.CheckSessionCookieSameSiteMode = secureCookies ? SameSiteMode.None : SameSiteMode.Lax;
            options.UserInteraction.LoginUrl = AccountEndpoints.LoginPath;
            options.UserInteraction.LogoutUrl = AccountEndpoints.LogoutPath;
            options.UserInteraction.ErrorUrl = AccountEndpoints.ErrorPath;
        });
        if (builder.Environment.IsDevelopment())
        {
            identityServer.AddDeveloperSigningCredential(persistKey: false);
        }
        else
        {
            identityServer.AddSigningCredential(signingCertificate!);
        }

        identityServer.AddAspNetIdentity<ApplicationUser>();
        identityServer.AddEntityFrameworkOperationalStore<OperationalDatabaseContext>(options =>
        {
            options.DefaultSchema = IdentityPersistence.OperationalSchema;
            options.EnableTokenCleanup = false;
            options.ConfigureDbContext = dbOptions =>
            {
                var connectionString = builder.Configuration.GetConnectionString("Identity");
                if (!string.IsNullOrWhiteSpace(connectionString))
                {
                    IdentityPersistence.ConfigureOperational(dbOptions, connectionString);
                }
            };
        });
        Action<CookieAuthenticationOptions> identityCookie = options =>
        {
            options.Cookie.SameSite = secureCookies ? SameSiteMode.None : SameSiteMode.Lax;
            options.Cookie.SecurePolicy = secureCookies ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
            options.Cookie.HttpOnly = true;
        };
        builder.Services.ConfigureApplicationCookie(identityCookie);
        builder.Services.Configure<CookieAuthenticationOptions>(IdentityConstants.ExternalScheme, identityCookie);
        builder.Services.AddOptions<IdentityServerOptions>()
            .Configure<IOptions<IdentityAuthorityOptions>>((options, authority) =>
            {
                options.IssuerUri = authority.Value.Issuer;
            });
        builder.Services.RemoveAll<IClientStore>();
        builder.Services.AddSingleton<IClientStore>(provider => new InMemoryClientStore(
            IdentityAuthorityModels.CreateClients(
                provider.GetRequiredService<IOptions<IdentityAuthorityOptions>>().Value)));
        builder.Services.RemoveAll<IResourceStore>();
        builder.Services.AddSingleton<IResourceStore>(provider =>
        {
            var authority = provider.GetRequiredService<IOptions<IdentityAuthorityOptions>>().Value;
            return new InMemoryResourcesStore(
                IdentityAuthorityModels.CreateIdentityResources(),
                IdentityAuthorityModels.CreateApiResources(authority),
                IdentityAuthorityModels.CreateApiScopes(authority));
        });
        builder.Services.RemoveAll<ICustomAuthorizeRequestValidator>();
        builder.Services.AddTransient<ICustomAuthorizeRequestValidator, RequiredApiScopeAuthorizeValidator>();
        builder.Services.RemoveAll<IRefreshTokenService>();
        builder.Services.AddTransient<IRefreshTokenService>(provider =>
        {
            var serverOptions = provider.GetRequiredService<IOptions<IdentityServerOptions>>().Value;
            return new RefreshTokenChainService(
                provider.GetRequiredService<IRefreshTokenStore>(),
                provider.GetRequiredService<IProfileService>(),
                provider.GetRequiredService<TimeProvider>(),
                serverOptions.PersistentGrants,
                provider.GetRequiredService<ILogger<DefaultRefreshTokenService>>(),
                provider.GetRequiredService<IPersistedGrantStore>(),
                provider.GetRequiredService<ILogger<RefreshTokenChainService>>());
        });
        builder.Services.AddScoped<IIdentitySeeder>(provider => new IdentitySeeder(
            provider.GetRequiredService<IdentityDatabaseContext>(),
            provider.GetRequiredService<UserManager<ApplicationUser>>(),
            provider.GetRequiredService<RoleManager<IdentityRole>>(),
            provider.GetRequiredService<IHostEnvironment>(),
            provider.GetRequiredService<IOptions<IdentitySeedOptions>>()));
        builder.Services.AddHostedService<IdentitySeedHostedService>();
        builder.Services.AddAntiforgery();
        builder.Services.AddAuthorization();
        builder.Services.AddHostHealth("Identity");
        builder.Services.AddApiProblemDetails();
        builder.Services.AddFoundationAuditTrail();

        var app = builder.Build();
        app.UseApiProblemDetails();
        app.UseRouting();
        app.UseIdentityServer();
        app.UseAuthorization();
        app.MapAccountEndpoints();
        app.MapHostHealth();
        app.Run();
    }

    private static X509Certificate2 LoadSigningCertificate(IConfiguration configuration)
    {
        var path = configuration["Auth:SigningCertificatePath"];
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            throw new InvalidOperationException(
                "Auth:SigningCertificatePath must point to a protected signing certificate outside Development.");
        }

        try
        {
            return X509CertificateLoader.LoadPkcs12FromFile(
                path, configuration["Auth:SigningCertificatePassword"]);
        }
        catch (Exception)
        {
            throw new InvalidOperationException("The configured signing certificate could not be loaded.");
        }
    }
}
