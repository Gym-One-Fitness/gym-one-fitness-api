using Duende.IdentityServer;
using Duende.IdentityServer.Models;
using GymOneFitness.IdentityServer.Configuration;

namespace GymOneFitness.IdentityServer.Identity;

internal static class IdentityAuthorityModels
{
    public const int AccessTokenLifetimeSeconds = 15 * 60;
    public const int SlidingRefreshTokenLifetimeSeconds = 30 * 24 * 60 * 60;
    public const int AbsoluteRefreshTokenLifetimeSeconds = 90 * 24 * 60 * 60;

    public static IReadOnlyList<IdentityResource> CreateIdentityResources() =>
    [
        new IdentityResource(IdentityServerConstants.StandardScopes.OpenId, "Your account", ["sub"])
    ];

    public static IReadOnlyList<ApiScope> CreateApiScopes(IdentityAuthorityOptions options) =>
    [
        new ApiScope(options.ApiScope, "Gym One Fitness API")
    ];

    public static IReadOnlyList<ApiResource> CreateApiResources(IdentityAuthorityOptions options) =>
    [
        new ApiResource(options.ApiAudience, "Gym One Fitness API")
        {
            Scopes = { options.ApiScope },
            UserClaims = { "role" }
        }
    ];

    public static IReadOnlyList<Client> CreateClients(IdentityAuthorityOptions options) =>
    [
        CreateMobileClient(options),
        CreateWebClient(options)
    ];

    private static Client CreateMobileClient(IdentityAuthorityOptions options)
    {
        var client = CreateCommonClient(options, options.Mobile);
        client.ClientName = "Gym One Fitness mobile (local)";
        client.RequireClientSecret = false;
        return client;
    }

    private static Client CreateWebClient(IdentityAuthorityOptions options)
    {
        var client = CreateCommonClient(options, options.Web);
        client.ClientName = "Gym One Fitness web (local)";
        client.RequireClientSecret = true;
        client.ClientSecrets.Add(new Secret(options.WebClientSecret.Sha256()));
        return client;
    }

    private static Client CreateCommonClient(IdentityAuthorityOptions options, IdentityClientOptions registration) =>
        new()
        {
            ClientId = registration.ClientId,
            AllowedGrantTypes = GrantTypes.Code,
            RequirePkce = true,
            AllowPlainTextPkce = false,
            RedirectUris = [.. registration.RedirectUris],
            PostLogoutRedirectUris = [.. registration.PostLogoutRedirectUris],
            AllowedScopes =
            {
                IdentityServerConstants.StandardScopes.OpenId,
                options.ApiScope,
                IdentityServerConstants.StandardScopes.OfflineAccess
            },
            AllowOfflineAccess = true,
            AccessTokenLifetime = AccessTokenLifetimeSeconds,
            RefreshTokenUsage = TokenUsage.OneTimeOnly,
            RefreshTokenExpiration = TokenExpiration.Sliding,
            SlidingRefreshTokenLifetime = SlidingRefreshTokenLifetimeSeconds,
            AbsoluteRefreshTokenLifetime = AbsoluteRefreshTokenLifetimeSeconds,
            RequireConsent = false,
            EnableLocalLogin = true
        };
}
