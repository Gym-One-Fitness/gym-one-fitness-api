using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Duende.IdentityServer.EntityFramework.Options;
using GymOneFitness.IdentityServer.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace GymOneFitness.IntegrationTests;

public sealed partial class IdentityAuthorityTests(IdentityServerPostgresFixture fixture)
    : IClassFixture<IdentityServerPostgresFixture>
{
    private const string BaseAddress = "http://localhost";

    [Fact]
    public async Task DiscoveryPublishesConfiguredIssuerAndSigningKeys()
    {
        await using var scenario = await IdentityScenario.CreateAsync(fixture);

        using var discovery = await scenario.Client.GetAsync("/.well-known/openid-configuration");
        Assert.Equal(HttpStatusCode.OK, discovery.StatusCode);
        using var document = JsonDocument.Parse(await discovery.Content.ReadAsStringAsync());
        var root = document.RootElement;
        Assert.Equal(scenario.Settings.Issuer, root.GetProperty("issuer").GetString());
        Assert.Equal("http://localhost/connect/authorize", root.GetProperty("authorization_endpoint").GetString());
        Assert.Equal("http://localhost/connect/token", root.GetProperty("token_endpoint").GetString());
        Assert.Equal("http://localhost/connect/endsession", root.GetProperty("end_session_endpoint").GetString());
        Assert.Equal("http://localhost/connect/userinfo", root.GetProperty("userinfo_endpoint").GetString());
        Assert.Contains("code", root.GetProperty("response_types_supported").EnumerateArray().Select(item => item.GetString()));
        Assert.Contains("S256", root.GetProperty("code_challenge_methods_supported").EnumerateArray().Select(item => item.GetString()));

        var jwksUri = root.GetProperty("jwks_uri").GetString();
        Assert.NotNull(jwksUri);
        using var jwks = await scenario.Client.GetAsync(new Uri(jwksUri).PathAndQuery);
        Assert.Equal(HttpStatusCode.OK, jwks.StatusCode);
        using var jwksDocument = JsonDocument.Parse(await jwks.Content.ReadAsStringAsync());
        var key = Assert.Single(jwksDocument.RootElement.GetProperty("keys").EnumerateArray());
        Assert.Equal("RSA", key.GetProperty("kty").GetString());
        Assert.Equal("sig", key.GetProperty("use").GetString());
        Assert.False(key.TryGetProperty("d", out _));
    }

    [Fact]
    public async Task BothClientsCompleteAuthorizationCodeFlowsWithExpectedClaimsAndOptionalRefresh()
    {
        await using var scenario = await IdentityScenario.CreateAsync(fixture);

        foreach (var clientType in new[] { ClientType.Mobile, ClientType.Web })
        {
            var pkce = Pkce.Create();
            var fullScope = "openid gym.api offline_access";
            var code = await scenario.AuthorizeAndLoginAsync(clientType, fullScope, pkce.Challenge);
            var tokens = await scenario.ExchangeCodeAsync(clientType, code, pkce.Verifier);
            Assert.Equal(HttpStatusCode.OK, tokens.StatusCode);
            Assert.NotNull(tokens.AccessToken);
            Assert.NotNull(tokens.IdentityToken);
            Assert.NotNull(tokens.RefreshToken);
            Assert.Equal(900, tokens.ExpiresIn);
            AssertTokenClaims(tokens.AccessToken!, scenario.Settings, clientType);
            AssertIdentityTokenClaims(tokens.IdentityToken!, scenario.Settings, clientType);

            var withoutOffline = Pkce.Create();
            var codeNoRefresh = await scenario.AuthorizeAndLoginAsync(
                clientType, "openid gym.api", withoutOffline.Challenge);
            var noRefreshTokens = await scenario.ExchangeCodeAsync(clientType, codeNoRefresh, withoutOffline.Verifier);
            Assert.Equal(HttpStatusCode.OK, noRefreshTokens.StatusCode);
            Assert.NotNull(noRefreshTokens.AccessToken);
            Assert.Null(noRefreshTokens.RefreshToken);
        }
    }

    [Fact]
    public async Task InvalidRedirectMissingApiScopeAndBadCredentialsAreRejectedSafely()
    {
        await using var scenario = await IdentityScenario.CreateAsync(fixture);

        foreach (var clientType in new[] { ClientType.Mobile, ClientType.Web })
        {
            var pkce = Pkce.Create();
            using var missingScope = await scenario.AuthorizeRequestAsync(
                clientType, "openid", pkce.Challenge, redirectUri: scenario.RedirectUri(clientType));
            var missingScopeBody = await missingScope.Content.ReadAsStringAsync();
            var missingScopeLocation = missingScope.Headers.Location?.ToString() ?? string.Empty;
            if (Uri.TryCreate(new Uri("http://localhost"), missingScopeLocation, out var errorUri)
                && errorUri.IsLoopback
                && errorUri.AbsolutePath != scenario.RedirectUri(clientType))
            {
                using var errorPage = await scenario.Client.GetAsync(errorUri.PathAndQuery);
                missingScopeBody = await errorPage.Content.ReadAsStringAsync();
            }

            var missingScopeCombined = missingScopeLocation + "\n" + missingScopeBody;
            AssertNoCode(missingScopeCombined);
            Assert.Contains("invalid_scope", missingScopeCombined, StringComparison.OrdinalIgnoreCase);

            using var invalidRedirect = await scenario.AuthorizeRequestAsync(
                clientType, "openid gym.api", pkce.Challenge, redirectUri: "https://evil.example/callback");
            var invalidRedirectBody = await invalidRedirect.Content.ReadAsStringAsync();
            Assert.DoesNotContain("evil.example", invalidRedirect.Headers.Location?.ToString() ?? string.Empty);
            Assert.DoesNotContain("code=", invalidRedirect.Headers.Location?.ToString() ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("code=", invalidRedirectBody, StringComparison.OrdinalIgnoreCase);

            var login = await scenario.BeginLoginAsync(clientType, "openid gym.api", pkce.Challenge);
            var failedLogin = await scenario.SubmitLoginAsync(login, IdentitySeeder.Subject, "wrong-password");
            Assert.Equal(HttpStatusCode.OK, failedLogin.Response.StatusCode);
            Assert.Null(failedLogin.Response.Headers.Location);
            Assert.Contains("Invalid username or password.", failedLogin.Body);
            Assert.DoesNotContain("wrong-password", failedLogin.Body);
        }
    }

    [Fact]
    public async Task WrongPkceWrongClientSecretAndUntrustedReturnUrlAreRejected()
    {
        await using var scenario = await IdentityScenario.CreateAsync(fixture);

        var pkce = Pkce.Create();
        var code = await scenario.AuthorizeAndLoginAsync(ClientType.Web, "openid gym.api", pkce.Challenge);
        var wrongVerifier = await scenario.ExchangeCodeAsync(ClientType.Web, code, Pkce.Create().Verifier);
        Assert.Equal(HttpStatusCode.BadRequest, wrongVerifier.StatusCode);
        Assert.Equal("invalid_grant", wrongVerifier.Error);

        var second = Pkce.Create();
        var code2 = await scenario.AuthorizeAndLoginAsync(ClientType.Web, "openid gym.api", second.Challenge);
        var wrongSecret = await scenario.ExchangeCodeAsync(
            ClientType.Web, code2, second.Verifier, clientSecretOverride: "wrong-fictional-secret");
        Assert.Contains(wrongSecret.StatusCode, new[] { HttpStatusCode.Unauthorized, HttpStatusCode.BadRequest });
        Assert.Equal("invalid_client", wrongSecret.Error);
        Assert.DoesNotContain("wrong-fictional-secret", wrongSecret.RawBody);

        var third = Pkce.Create();
        using var anonymous = scenario.CreateNewClient();
        var login = await scenario.BeginLoginAsync(ClientType.Web, "openid gym.api", third.Challenge, anonymous);
        var untrusted = await scenario.SubmitLoginAsync(
            login, IdentitySeeder.Subject, IdentityScenario.SeedPassword, "https://evil.example/steal", anonymous);
        Assert.Equal(HttpStatusCode.BadRequest, untrusted.Response.StatusCode);
        Assert.Null(untrusted.Response.Headers.Location);
    }

    [Fact]
    public async Task RefreshReplayRevokesOnlyAffectedChainAndRejectsWrongClient()
    {
        await using var scenario = await IdentityScenario.CreateAsync(fixture);
        var (mobileClient, mobileTokens) = await SignInWithRefreshAsync(scenario, ClientType.Mobile);
        var rotated = await scenario.RefreshTokenAsync(
            ClientType.Mobile, mobileTokens.RefreshToken!, http: mobileClient);
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        Assert.NotNull(rotated.RefreshToken);
        Assert.NotEqual(mobileTokens.RefreshToken, rotated.RefreshToken);

        var replay = await scenario.RefreshTokenAsync(
            ClientType.Mobile, mobileTokens.RefreshToken!, http: mobileClient);
        Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);
        Assert.Equal("invalid_grant", replay.Error);

        var revoked = await scenario.RefreshTokenAsync(
            ClientType.Mobile, rotated.RefreshToken!, http: mobileClient);
        Assert.Equal(HttpStatusCode.BadRequest, revoked.StatusCode);
        Assert.Equal("invalid_grant", revoked.Error);

        var (otherClient, otherTokens) = await SignInWithRefreshAsync(scenario, ClientType.Mobile);
        var otherRotated = await scenario.RefreshTokenAsync(
            ClientType.Mobile, otherTokens.RefreshToken!, http: otherClient);
        Assert.Equal(HttpStatusCode.OK, otherRotated.StatusCode);
        Assert.NotNull(otherRotated.RefreshToken);

        using var webClient = scenario.CreateNewClient();
        var wrongClient = await scenario.RefreshTokenAsync(
            ClientType.Web, otherRotated.RefreshToken!, http: webClient);
        Assert.Equal(HttpStatusCode.BadRequest, wrongClient.StatusCode);
        Assert.Equal("invalid_grant", wrongClient.Error);

        var stillValid = await scenario.RefreshTokenAsync(
            ClientType.Mobile, otherRotated.RefreshToken!, http: otherClient);
        Assert.Equal(HttpStatusCode.OK, stillValid.StatusCode);
    }

    [Fact]
    public async Task RefreshTokenExpiresAfterThirtyDaysWithoutRefresh()
    {
        await using var scenario = await IdentityScenario.CreateAsync(fixture);
        var (client, tokens) = await SignInWithRefreshAsync(scenario, ClientType.Mobile);
        scenario.Host.Clock.Advance(TimeSpan.FromDays(30) + TimeSpan.FromMinutes(1));

        var expired = await scenario.RefreshTokenAsync(
            ClientType.Mobile, tokens.RefreshToken!, http: client);
        Assert.Equal(HttpStatusCode.BadRequest, expired.StatusCode);
        Assert.Equal("invalid_grant", expired.Error);
    }

    [Fact]
    public async Task RefreshTokenSlidesWithinThirtyDaysButStopsAtNinetyDayAbsoluteLimit()
    {
        await using var scenario = await IdentityScenario.CreateAsync(fixture);
        var (client, tokens) = await SignInWithRefreshAsync(scenario, ClientType.Mobile);
        var current = tokens;
        foreach (var _ in Enumerable.Range(0, 4))
        {
            scenario.Host.Clock.Advance(TimeSpan.FromDays(20));
            var refreshed = await scenario.RefreshTokenAsync(
                ClientType.Mobile, current.RefreshToken!, http: client);
            Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
            Assert.NotNull(refreshed.RefreshToken);
            current = refreshed;
        }

        scenario.Host.Clock.Advance(TimeSpan.FromDays(10) + TimeSpan.FromMinutes(1));
        var absoluteExpired = await scenario.RefreshTokenAsync(
            ClientType.Mobile, current.RefreshToken!, http: client);
        Assert.Equal(HttpStatusCode.BadRequest, absoluteExpired.StatusCode);
        Assert.Equal("invalid_grant", absoluteExpired.Error);
    }

    [Fact]
    public async Task RefreshTokenWorksAcrossHostRestartUsingPersistedGrantStore()
    {
        var initial = await IdentityScenario.CreateAsync(fixture);
        TokenResult tokens;
        IdentityServerTestSettings settings;
        try
        {
            settings = initial.Settings;
            var (client, issued) = await SignInWithRefreshAsync(initial, ClientType.Web);
            tokens = issued;
            Assert.False(string.IsNullOrWhiteSpace(tokens.RefreshToken));
            _ = client;
        }
        finally
        {
            await initial.DisposeAsync();
        }

        await using var restarted = await IdentityScenario.ConnectAsync(fixture, settings);
        using var newClient = restarted.CreateNewClient();
        var refreshed = await restarted.RefreshTokenAsync(
            ClientType.Web, tokens.RefreshToken!, http: newClient);
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        Assert.NotNull(refreshed.AccessToken);
        Assert.NotNull(refreshed.RefreshToken);
        Assert.NotEqual(tokens.RefreshToken, refreshed.RefreshToken);
    }

    [Theory]
    [InlineData(ClientType.Mobile)]
    [InlineData(ClientType.Web)]
    public async Task LocalLogoutRevokesCurrentSessionRefreshChainAndPreservesOtherSession(ClientType type)
    {
        await using var scenario = await IdentityScenario.CreateAsync(fixture);
        var (firstClient, firstTokens) = await SignInWithRefreshAsync(scenario, type);
        var firstRotated = await scenario.RefreshTokenAsync(type, firstTokens.RefreshToken!, http: firstClient);
        Assert.Equal(HttpStatusCode.OK, firstRotated.StatusCode);
        Assert.NotNull(firstRotated.RefreshToken);

        var (secondClient, secondTokens) = await SignInWithRefreshAsync(scenario, type);
        var secondRotated = await scenario.RefreshTokenAsync(type, secondTokens.RefreshToken!, http: secondClient);
        Assert.Equal(HttpStatusCode.OK, secondRotated.StatusCode);
        Assert.NotNull(secondRotated.RefreshToken);

        await scenario.LogoutAsync(type, firstTokens.IdentityToken!, firstClient);

        var rejected = await scenario.RefreshTokenAsync(type, firstRotated.RefreshToken!, http: firstClient);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Equal("invalid_grant", rejected.Error);

        var preserved = await scenario.RefreshTokenAsync(type, secondRotated.RefreshToken!, http: secondClient);
        Assert.Equal(HttpStatusCode.OK, preserved.StatusCode);
        Assert.NotNull(preserved.AccessToken);
    }

    [Fact]
    public async Task InvalidAuthorityConfigurationFailsStartup()
    {
        await fixture.ResetAsync();
        await fixture.MigrateAsync();
        await AssertConfigurationFailureAsync(
            new IdentityServerTestSettings { Issuer = "not-a-uri", SeedEnabled = false }, "Auth:Issuer");
        await AssertConfigurationFailureAsync(
            new IdentityServerTestSettings { MobileRedirectUri = "not-a-uri", SeedEnabled = false },
            "Auth:Mobile:RedirectUris");
        await AssertConfigurationFailureAsync(
            new IdentityServerTestSettings { WebClientSecret = "", SeedEnabled = false }, "Auth:WebClientSecret");
    }

    [Fact]
    public async Task ProductionRefusesMissingSigningCertificate()
    {
        await fixture.ResetAsync();
        await fixture.MigrateAsync();
        await using var host = new IdentityTestHost(
            fixture, new IdentityServerTestSettings { Environment = "Production", SeedEnabled = false });
        var failure = await Assert.ThrowsAnyAsync<Exception>(() =>
        {
            using var client = host.Factory.CreateClient();
            return Task.CompletedTask;
        });
        Assert.Contains("SigningCertificatePath", failure.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task IssuedTokensFailValidationForWrongIssuerOrAudience()
    {
        await using var scenario = await IdentityScenario.CreateAsync(fixture);
        var pkce = Pkce.Create();
        var code = await scenario.AuthorizeAndLoginAsync(ClientType.Web, "openid gym.api offline_access", pkce.Challenge);
        var tokens = await scenario.ExchangeCodeAsync(ClientType.Web, code, pkce.Verifier);
        Assert.Equal(HttpStatusCode.OK, tokens.StatusCode);

        using var discovery = await scenario.Client.GetAsync("/.well-known/openid-configuration");
        using var discoveryDocument = JsonDocument.Parse(await discovery.Content.ReadAsStringAsync());
        var jwksPath = new Uri(discoveryDocument.RootElement.GetProperty("jwks_uri").GetString()!).PathAndQuery;
        using var jwksResponse = await scenario.Client.GetAsync(jwksPath);
        var keys = new JsonWebKeySet(await jwksResponse.Content.ReadAsStringAsync()).GetSigningKeys();
        var handler = new JsonWebTokenHandler();
        TokenValidationParameters Parameters(string issuer, string audience) => new()
        {
            ValidIssuer = issuer,
            ValidAudience = audience,
            IssuerSigningKeys = keys,
            ValidateLifetime = false
        };

        Assert.True((await handler.ValidateTokenAsync(
            tokens.AccessToken!, Parameters(scenario.Settings.Issuer, "gym.api"))).IsValid);
        Assert.False((await handler.ValidateTokenAsync(
            tokens.AccessToken!, Parameters("https://wrong-issuer.example", "gym.api"))).IsValid);
        Assert.False((await handler.ValidateTokenAsync(
            tokens.AccessToken!, Parameters(scenario.Settings.Issuer, "wrong.api"))).IsValid);

        Assert.True((await handler.ValidateTokenAsync(
            tokens.IdentityToken!, Parameters(scenario.Settings.Issuer, scenario.Settings.WebClientId))).IsValid);
        Assert.False((await handler.ValidateTokenAsync(
            tokens.IdentityToken!, Parameters("https://wrong-issuer.example", scenario.Settings.WebClientId))).IsValid);
        Assert.False((await handler.ValidateTokenAsync(
            tokens.IdentityToken!, Parameters(scenario.Settings.Issuer, "wrong-client"))).IsValid);
    }

    [Fact]
    public async Task LogsAndResponsesDoNotExposeSecretsCodesOrTokensAndSigningKeyIsEphemeral()
    {
        await using var scenario = await IdentityScenario.CreateAsync(fixture);
        using var client = scenario.CreateNewClient();
        var pkce = Pkce.Create();
        var code = await scenario.AuthorizeAndLoginAsync(
            ClientType.Web, "openid gym.api offline_access", pkce.Challenge, client);
        var tokens = await scenario.ExchangeCodeAsync(ClientType.Web, code, pkce.Verifier, http: client);
        Assert.Equal(HttpStatusCode.OK, tokens.StatusCode);
        Assert.NotNull(tokens.RefreshToken);
        var rotated = await scenario.RefreshTokenAsync(
            ClientType.Web, tokens.RefreshToken!, http: client);
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        Assert.NotNull(rotated.RefreshToken);

        using var anonymous = scenario.CreateNewClient();
        const string wrongSecret = "wrong-fictional-secret-value";
        var rejected = await scenario.RefreshTokenAsync(
            ClientType.Web, rotated.RefreshToken!, wrongSecret, anonymous);
        Assert.NotEqual(HttpStatusCode.OK, rejected.StatusCode);
        Assert.DoesNotContain(wrongSecret, rejected.RawBody, StringComparison.Ordinal);

        var logs = scenario.Host.EmittedLogs;
        Assert.NotEmpty(logs);
        Assert.Contains(logs.Split('\n', StringSplitOptions.RemoveEmptyEntries), line =>
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            var message = root.GetProperty("message").GetString() ?? string.Empty;
            var details = root.TryGetProperty("fields", out var fields)
                && fields.TryGetProperty("@Details", out var detailValue)
                ? detailValue.GetString() ?? string.Empty
                : string.Empty;
            return message.Contains("\"AuthorizationCode\": \"[REDACTED]\"", StringComparison.Ordinal)
                && message.Contains("\"code\": \"[REDACTED]\"", StringComparison.Ordinal)
                && message.Contains("\"code_verifier\": \"[REDACTED]\"", StringComparison.Ordinal)
                && details.Contains("\"code_verifier\": \"[REDACTED]\"", StringComparison.Ordinal);
        });
        Assert.DoesNotContain("****", logs, StringComparison.Ordinal);
        foreach (var secret in new[]
                 {
                     IdentityScenario.SeedPassword,
                     scenario.Settings.WebClientSecret,
                     code,
                     pkce.Verifier,
                     pkce.Challenge,
                     tokens.AccessToken!,
                     tokens.IdentityToken!,
                     tokens.RefreshToken!,
                     rotated.RefreshToken!,
                     wrongSecret
                 })
        {
            Assert.DoesNotContain(secret, logs, StringComparison.Ordinal);
        }

        var environment = scenario.Host.Factory.Services.GetRequiredService<IHostEnvironment>();
        Assert.False(File.Exists(Path.Combine(environment.ContentRootPath, "tempkey.jwk")));
        Assert.False(File.Exists(Path.Combine(AppContext.BaseDirectory, "tempkey.jwk")));
    }

    [Fact]
    public async Task DevelopmentHttpSignInCookiesAreBrowserCompatibleAndCompleteTheCodeFlow()
    {
        await using var scenario = await IdentityScenario.CreateAsync(fixture);
        using var client = scenario.CreateNewClient();
        var pkce = Pkce.Create();
        var login = await scenario.BeginLoginAsync(
            ClientType.Web, "openid gym.api offline_access", pkce.Challenge, client);
        var submitted = await scenario.SubmitLoginAsync(
            login, IdentitySeeder.Subject, IdentityScenario.SeedPassword, http: client);
        Assert.Equal(HttpStatusCode.Found, submitted.Response.StatusCode);

        Assert.True(submitted.Response.Headers.TryGetValues("Set-Cookie", out var setCookie));
        var cookies = setCookie.ToArray();
        Assert.NotEmpty(cookies);
        foreach (var cookie in cookies)
        {
            if (cookie.Contains("samesite=none", StringComparison.OrdinalIgnoreCase))
            {
                Assert.Contains("; secure", cookie, StringComparison.OrdinalIgnoreCase);
            }
        }

        var identityCookie = Assert.Single(cookies, cookie =>
            cookie.StartsWith(".AspNetCore.Identity.Application=", StringComparison.Ordinal));
        Assert.Contains("samesite=lax", identityCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", identityCookie, StringComparison.OrdinalIgnoreCase);

        var returnUrl = submitted.Response.Headers.Location!.ToString();
        using var callback = await client.GetAsync(returnUrl);
        Assert.True(callback.StatusCode is HttpStatusCode.Found or HttpStatusCode.SeeOther);
        var callbackLocation = callback.Headers.Location!.ToString();
        Assert.StartsWith(scenario.RedirectUri(ClientType.Web), callbackLocation, StringComparison.Ordinal);
        Assert.Contains("code=", callbackLocation, StringComparison.Ordinal);
    }

    private async Task AssertConfigurationFailureAsync(
        IdentityServerTestSettings settings, string expectedMessage)
    {
        await using var host = new IdentityTestHost(fixture, settings);
        var failure = await Assert.ThrowsAnyAsync<Exception>(() =>
        {
            using var client = host.Factory.CreateClient();
            return Task.CompletedTask;
        });
        Assert.Contains(expectedMessage, failure.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<(HttpClient Client, TokenResult Tokens)> SignInWithRefreshAsync(
        IdentityScenario scenario, ClientType type)
    {
        var client = scenario.CreateNewClient();
        var pkce = Pkce.Create();
        var code = await scenario.AuthorizeAndLoginAsync(
            type, "openid gym.api offline_access", pkce.Challenge, client);
        var tokens = await scenario.ExchangeCodeAsync(type, code, pkce.Verifier, http: client);
        Assert.Equal(HttpStatusCode.OK, tokens.StatusCode);
        Assert.NotNull(tokens.RefreshToken);
        return (client, tokens);
    }

    private static void AssertTokenClaims(string accessToken, IdentityServerTestSettings settings, ClientType clientType)
    {
        using var document = JsonDocument.Parse(Base64UrlDecode(accessToken.Split('.')[1]));
        var root = document.RootElement;
        Assert.Equal(settings.Issuer, root.GetProperty("iss").GetString());
        Assert.Equal(IdentitySeeder.Subject, root.GetProperty("sub").GetString());
        Assert.Contains("gym.api", Audiences(root));
        Assert.Contains("gym.api", Scopes(root));
        Assert.Equal("Customer", root.GetProperty("role").GetString());
        Assert.Equal(900, root.GetProperty("exp").GetInt64() - root.GetProperty("iat").GetInt64());
        _ = clientType;
    }

    private static void AssertIdentityTokenClaims(string idToken, IdentityServerTestSettings settings, ClientType clientType)
    {
        using var document = JsonDocument.Parse(Base64UrlDecode(idToken.Split('.')[1]));
        var root = document.RootElement;
        Assert.Equal(settings.Issuer, root.GetProperty("iss").GetString());
        Assert.Equal(IdentitySeeder.Subject, root.GetProperty("sub").GetString());
        var clientId = clientType == ClientType.Mobile ? settings.MobileClientId : settings.WebClientId;
        Assert.Contains(clientId, Audiences(root));
    }

    private static string[] Audiences(JsonElement root) =>
        root.GetProperty("aud").ValueKind == JsonValueKind.Array
            ? root.GetProperty("aud").EnumerateArray().Select(item => item.GetString()!).ToArray()
            : [root.GetProperty("aud").GetString()!];

    private static string[] Scopes(JsonElement root) =>
        root.GetProperty("scope").ValueKind == JsonValueKind.Array
            ? root.GetProperty("scope").EnumerateArray().Select(item => item.GetString()!).ToArray()
            : root.GetProperty("scope").GetString()!.Split(' ');

    private static void AssertNoCode(string response)
    {
        Assert.DoesNotContain("code=", response, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("access_token", response, StringComparison.OrdinalIgnoreCase);
    }

    private static byte[] Base64UrlDecode(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');
        padded += (padded.Length % 4) switch
        {
            2 => "==",
            3 => "=",
            _ => string.Empty
        };
        return Convert.FromBase64String(padded);
    }
}

public enum ClientType
{
    Mobile,
    Web
}

internal sealed class Pkce
{
    public required string Verifier { get; init; }
    public required string Challenge { get; init; }

    public static Pkce Create()
    {
        var verifier = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var challenge = Convert.ToBase64String(
                System.Security.Cryptography.SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return new Pkce { Verifier = verifier, Challenge = challenge };
    }
}

internal sealed record TokenResult(
    HttpStatusCode StatusCode, string RawBody, string? AccessToken, string? IdentityToken, string? RefreshToken,
    int ExpiresIn, string? Error);

internal sealed record LoginSubmission(HttpResponseMessage Response, string Body);

internal sealed record LoginPage(string ReturnUrl, string AntiforgeryToken);

internal sealed partial class IdentityScenario : IAsyncDisposable
{
    internal const string SeedPassword = IdentityPersistenceTests.SeedPassword;

    private IdentityScenario(IdentityTestHost host, HttpClient client, IdentityServerTestSettings settings)
    {
        Host = host;
        Client = client;
        Settings = settings;
    }

    public IdentityTestHost Host { get; }
    public HttpClient Client { get; }
    public IdentityServerTestSettings Settings { get; }

    public static async Task<IdentityScenario> CreateAsync(
        IdentityServerPostgresFixture fixture, IdentityServerTestSettings? settings = null)
    {
        await fixture.ResetAsync();
        await fixture.MigrateAsync();
        return await ConnectAsync(fixture, settings ?? IdentityServerTestSettings.Create());
    }

    public static async Task<IdentityScenario> ConnectAsync(
        IdentityServerPostgresFixture fixture, IdentityServerTestSettings settings)
    {
        var host = new IdentityTestHost(fixture, settings);
        var client = host.Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true,
            BaseAddress = new Uri("http://localhost")
        });
        // Starting the client triggers host startup and guarded seeding.
        using var probe = await client.GetAsync("/health/live");
        return new IdentityScenario(host, client, settings);
    }

    public string RedirectUri(ClientType type) =>
        type == ClientType.Mobile ? Settings.MobileRedirectUri : Settings.WebRedirectUri;

    public string PostLogoutRedirectUri(ClientType type) =>
        type == ClientType.Mobile ? Settings.MobilePostLogoutRedirectUri : Settings.WebPostLogoutRedirectUri;

    public string ClientId(ClientType type) =>
        type == ClientType.Mobile ? Settings.MobileClientId : Settings.WebClientId;

    public HttpClient CreateNewClient() => Host.Factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false,
        HandleCookies = true,
        BaseAddress = new Uri("http://localhost")
    });

    public async Task<string> AuthorizeAndLoginAsync(
        ClientType type, string scope, string codeChallenge, HttpClient? http = null)
    {
        var client = http ?? Client;
        var initial = await AuthorizeRequestAsync(type, scope, codeChallenge, RedirectUri(type), client);
        Assert.True(initial.StatusCode is HttpStatusCode.Found or HttpStatusCode.SeeOther);
        var location = initial.Headers.Location!.ToString();
        var locationUri = new Uri(new Uri("http://localhost"), location);
        if (locationUri.AbsolutePath == AccountEndpoints.LoginPath)
        {
            using var loginPage = await client.GetAsync(location);
            Assert.Equal(HttpStatusCode.OK, loginPage.StatusCode);
            var html = await loginPage.Content.ReadAsStringAsync();
            var token = AntiforgeryPattern().Match(html).Groups[1].Value;
            Assert.NotEmpty(token);
            var query = QueryHelpers.ParseQuery(locationUri.Query);
            var login = new LoginPage(query["ReturnUrl"].ToString(), WebUtility.HtmlDecode(token));
            var submitted = await SubmitLoginAsync(login, IdentitySeeder.Subject, SeedPassword, http: client);
            Assert.True(submitted.Response.StatusCode is HttpStatusCode.Found or HttpStatusCode.SeeOther);
            var returnUrl = submitted.Response.Headers.Location!.ToString();
            using var callback = await client.GetAsync(returnUrl);
            Assert.True(callback.StatusCode is HttpStatusCode.Found or HttpStatusCode.SeeOther);
            location = callback.Headers.Location!.ToString();
        }

        Assert.StartsWith(RedirectUri(type), location, StringComparison.Ordinal);
        var callbackQuery = QueryHelpers.ParseQuery(new Uri(location).Query);
        Assert.True(callbackQuery.TryGetValue("code", out var code));
        return code.ToString();
    }

    public async Task<HttpResponseMessage> AuthorizeRequestAsync(
        ClientType type, string scope, string codeChallenge, string redirectUri, HttpClient? http = null)
    {
        var client = http ?? Client;
        var url = QueryHelpers.AddQueryString("/connect/authorize", new Dictionary<string, string?>
        {
            ["client_id"] = ClientId(type),
            ["redirect_uri"] = redirectUri,
            ["response_type"] = "code",
            ["scope"] = scope,
            ["code_challenge"] = codeChallenge,
            ["code_challenge_method"] = "S256",
            ["state"] = "state-1",
            ["nonce"] = "nonce-1"
        });
        return await client.GetAsync(url);
    }

    public async Task<LoginPage> BeginLoginAsync(
        ClientType type, string scope, string codeChallenge, HttpClient? http = null)
    {
        var client = http ?? Client;
        var response = await AuthorizeRequestAsync(type, scope, codeChallenge, RedirectUri(type), client);
        Assert.True(response.StatusCode is HttpStatusCode.Found or HttpStatusCode.SeeOther);
        var location = response.Headers.Location!.ToString();
        Assert.Equal("/Account/Login", new Uri(new Uri("http://localhost"), location).AbsolutePath);
        using var loginPage = await client.GetAsync(location);
        Assert.Equal(HttpStatusCode.OK, loginPage.StatusCode);
        var html = await loginPage.Content.ReadAsStringAsync();
        var token = AntiforgeryPattern().Match(html).Groups[1].Value;
        Assert.NotEmpty(token);
        var query = QueryHelpers.ParseQuery(new Uri(new Uri("http://localhost"), location).Query);
        return new LoginPage(query["ReturnUrl"].ToString(), WebUtility.HtmlDecode(token));
    }

    public async Task<LoginSubmission> SubmitLoginAsync(
        LoginPage login, string username, string password, string? returnUrlOverride = null, HttpClient? http = null)
    {
        var client = http ?? Client;
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["username"] = username,
            ["password"] = password,
            ["returnUrl"] = returnUrlOverride ?? login.ReturnUrl,
            ["__RequestVerificationToken"] = login.AntiforgeryToken
        });
        var response = await client.PostAsync("/Account/Login", form);
        return new LoginSubmission(response, await response.Content.ReadAsStringAsync());
    }

    public async Task<TokenResult> ExchangeCodeAsync(
        ClientType type, string code, string codeVerifier, string? clientSecretOverride = null, HttpClient? http = null)
    {
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = ClientId(type),
            ["code"] = code,
            ["redirect_uri"] = RedirectUri(type),
            ["code_verifier"] = codeVerifier
        };
        return await TokenRequestAsync(type, form, clientSecretOverride, http);
    }

    public async Task<TokenResult> RefreshTokenAsync(
        ClientType type, string refreshToken, string? clientSecretOverride = null, HttpClient? http = null)
    {
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
            ["client_id"] = ClientId(type)
        };
        return await TokenRequestAsync(type, form, clientSecretOverride, http);
    }

    public async Task<string> LogoutAsync(ClientType type, string idToken, HttpClient? http = null)
    {
        var client = http ?? Client;
        var redirectUri = PostLogoutRedirectUri(type);
        var url = QueryHelpers.AddQueryString("/connect/endsession", new Dictionary<string, string?>
        {
            ["id_token_hint"] = idToken,
            ["post_logout_redirect_uri"] = redirectUri,
            ["state"] = "logout-state"
        });
        using var first = await client.GetAsync(url);
        Assert.True(first.StatusCode is HttpStatusCode.Found or HttpStatusCode.SeeOther);
        var location = first.Headers.Location!.ToString();
        var locationUri = new Uri(new Uri("http://localhost"), location);
        if (locationUri.AbsolutePath == AccountEndpoints.LogoutPath)
        {
            using var second = await client.GetAsync(locationUri.PathAndQuery);
            Assert.True(second.StatusCode is HttpStatusCode.Found or HttpStatusCode.SeeOther);
            location = second.Headers.Location!.ToString();
        }

        Assert.StartsWith(redirectUri, location, StringComparison.Ordinal);
        Assert.Contains("state=logout-state", location, StringComparison.Ordinal);
        return location;
    }

    private async Task<TokenResult> TokenRequestAsync(
        ClientType type, Dictionary<string, string> form, string? clientSecretOverride, HttpClient? http = null)
    {
        var client = http ?? Client;
        using var request = new HttpRequestMessage(HttpMethod.Post, "/connect/token")
        {
            Content = new FormUrlEncodedContent(form)
        };
        if (type == ClientType.Web)
        {
            var secret = clientSecretOverride ?? Settings.WebClientSecret;
            request.Headers.Authorization = new AuthenticationHeaderValue(
                "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{ClientId(type)}:{secret}")));
        }

        using var response = await client.SendAsync(request);
        var raw = await response.Content.ReadAsStringAsync();
        try
        {
            using var document = JsonDocument.Parse(raw);
            var root = document.RootElement;
            var expiresIn = root.TryGetProperty("expires_in", out var expiry) ? expiry.GetInt32() : 0;
            return new TokenResult(
                response.StatusCode,
                raw,
                root.TryGetProperty("access_token", out var access) ? access.GetString() : null,
                root.TryGetProperty("id_token", out var identity) ? identity.GetString() : null,
                root.TryGetProperty("refresh_token", out var refresh) ? refresh.GetString() : null,
                expiresIn,
                root.TryGetProperty("error", out var error) ? error.GetString() : null);
        }
        catch (JsonException)
        {
            return new TokenResult(response.StatusCode, raw, null, null, null, 0, "invalid_json");
        }
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await Host.DisposeAsync();
    }

    [GeneratedRegex("<input type=\"hidden\" name=\"__RequestVerificationToken\" value=\"([^\"]+)\"")]
    private static partial Regex AntiforgeryPattern();
}
