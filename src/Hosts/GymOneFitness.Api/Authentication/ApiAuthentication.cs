using System.Security.Claims;
using System.Text.Json;
using GymOneFitness.Api.Configuration;
using GymOneFitness.Api.Features.GetCurrentAccount;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace GymOneFitness.Api.Authentication;

internal static class ApiAuthentication
{
    public const string RequiredRole = "Customer";
    public const string IssuerClaimType = "iss";
    public const string SubjectClaimType = "sub";
    public const string ScopeClaimType = "scope";
    public const string RoleClaimType = "role";

    internal const string VerifiedIssuerItemKey = "GymOneFitness.Api.VerifiedIssuer";
    internal const string VerifiedSubjectItemKey = "GymOneFitness.Api.VerifiedSubject";

    public static IServiceCollection AddApiAuthentication(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<ApiAuthenticationOptions>()
            .Bind(configuration.GetSection(ApiAuthenticationOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<ApiAuthenticationOptions>, ApiAuthenticationOptionsValidator>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<ApiAuthenticationOptions>, IHostEnvironment, TimeProvider>(
                (options, authenticationOptions, environment, timeProvider) =>
                {
                    var authentication = authenticationOptions.Value;
                    options.Authority = authentication.Issuer;
                    options.MetadataAddress = string.IsNullOrWhiteSpace(authentication.MetadataAddress)
                        ? $"{authentication.Issuer.TrimEnd('/')}/.well-known/openid-configuration"
                        : authentication.MetadataAddress;
                    options.RequireHttpsMetadata = !environment.IsDevelopment();
                    options.IncludeErrorDetails = false;
                    options.MapInboundClaims = false;
                    options.SaveToken = false;
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuerSigningKey = true,
                        ValidateIssuer = true,
                        ValidIssuer = authentication.Issuer,
                        ValidateAudience = true,
                        ValidAudience = authentication.ApiAudience,
                        ValidateLifetime = true,
                        RequireExpirationTime = true,
                        RequireSignedTokens = true,
                        ClockSkew = TimeSpan.Zero,
                        NameClaimType = SubjectClaimType,
                        RoleClaimType = RoleClaimType,
                        LifetimeValidator = (notBefore, expires, _, _) =>
                        {
                            var now = timeProvider.GetUtcNow().UtcDateTime;
                            return expires is not null
                                && now < expires.Value
                                && (notBefore is null || now >= notBefore.Value);
                        }
                    };
                    options.Events = new JwtBearerEvents
                    {
                        OnTokenValidated = context =>
                        {
                            ValidateIdentity(context, authentication);
                            return Task.CompletedTask;
                        },
                        OnChallenge = async context =>
                        {
                            context.HandleResponse();
                            await AccountProblemResponse.AuthenticationRequired(context.HttpContext)
                                .ExecuteAsync(context.HttpContext);
                        }
                    };
                });

        services.AddAuthorization();
        return services;
    }

    private static void ValidateIdentity(TokenValidatedContext context, ApiAuthenticationOptions authentication)
    {
        var principal = context.Principal;
        if (principal is null)
        {
            context.Fail("The access token did not contain a principal.");
            return;
        }

        var issuers = principal.FindAll(IssuerClaimType).ToArray();
        if (issuers.Length != 1
            || !string.Equals(issuers[0].Value, authentication.Issuer, StringComparison.Ordinal))
        {
            context.Fail("The access token issuer was not exactly the configured issuer.");
            return;
        }

        var subjects = principal.FindAll(SubjectClaimType).ToArray();
        if (subjects.Length != 1 || string.IsNullOrWhiteSpace(subjects[0].Value))
        {
            context.Fail("The access token must contain one subject.");
            return;
        }

        if (!HasRequiredScope(principal, authentication.ApiScope))
        {
            context.Fail("The access token does not contain the required API scope.");
            return;
        }

        context.HttpContext.Items[VerifiedIssuerItemKey] = authentication.Issuer;
        context.HttpContext.Items[VerifiedSubjectItemKey] = subjects[0].Value;
    }

    private static bool HasRequiredScope(ClaimsPrincipal principal, string requiredScope)
    {
        foreach (var claim in principal.FindAll(ScopeClaimType))
        {
            foreach (var scope in ReadScopeValues(claim.Value))
            {
                if (string.Equals(scope, requiredScope, StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static IEnumerable<string> ReadScopeValues(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
        {
            string[]? parsed = null;
            try
            {
                parsed = JsonSerializer.Deserialize<string[]>(trimmed);
            }
            catch (JsonException)
            {
                // Treat malformed scope content as no scopes.
            }

            return parsed ?? [];
        }

        return trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }
}
