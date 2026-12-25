using System.Net;
using System.Text;
using System.Text.Json;
using GymOneFitness.Users.Contracts;
using Xunit.Sdk;

namespace GymOneFitness.IntegrationTests;

[Collection(AccountApiCollection.Name)]
public sealed class AccountReadAuthenticationTests(AccountApiFixture fixture)
{
    [Fact]
    public async Task RejectsMissingMalformedAndUnsignedAuthorizationHeaders()
    {
        await fixture.ResetAndSeedAsync();
        await using var host = new AccountApiTestHost(fixture);
        var now = host.Clock.GetUtcNow();
        var unsigned = AccountApiTokens.CreateUnsigned(now);
        var headers = new (string Scenario, string? Authorization)[]
        {
            ("missing header", null),
            ("empty header", ""),
            ("wrong scheme", "Basic ZmFic3R1ZGlhbA=="),
            ("missing credential", "Bearer"),
            ("empty credential", "Bearer "),
            ("malformed token", "Bearer fictional-not-a-jwt"),
            ("malformed three parts", "Bearer fictional.header.payload"),
            ("unsigned token", "Bearer " + unsigned)
        };

        foreach (var (scenario, authorization) in headers)
        {
            var response = await AccountApiAssertions.ReadAccountAsync(host, authorization);
            AssertAuthenticationRequired(response, scenario);
            Assert.DoesNotContain("fictional", response.RawBody, StringComparison.Ordinal);
            Assert.DoesNotContain(unsigned, response.RawBody, StringComparison.Ordinal);
        }

        AssertLogsAreSafe(host, [unsigned]);
    }

    [Fact]
    public async Task RejectsInvalidTokenClaimsLifetimeSignatureAndScope()
    {
        await fixture.ResetAndSeedAsync();
        await using var host = new AccountApiTestHost(fixture);
        var now = host.Clock.GetUtcNow();
        var missingExpiration = AccountApiTokens.CreateWithoutExpiration(fixture, now);
        using (var missingPayload = DecodePayload(missingExpiration))
        {
            Assert.False(missingPayload.RootElement.TryGetProperty("exp", out _));
        }

        var tokens = new (string Scenario, string Token)[]
        {
            ("expired", AccountApiTokens.Create(
                fixture, now, lifetime: TimeSpan.FromMinutes(-1), notBefore: now.AddMinutes(-10))),
            ("missing expiration", missingExpiration),
            ("not yet valid", AccountApiTokens.Create(
                fixture, now, notBefore: now.AddMinutes(5))),
            ("wrong issuer", AccountApiTokens.Create(
                fixture, now, issuer: "https://other-issuer.gymonefitness.test")),
            ("wrong audience", AccountApiTokens.Create(
                fixture, now, audience: "gym-mobile")),
            ("invalid signature", AccountApiTokens.Create(
                fixture, now, signingKey: fixture.OtherSigningKey)),
            ("id token without scope", AccountApiTokens.Create(
                fixture, now, audience: "gym-mobile", scope: null, role: null)),
            ("token without scope", AccountApiTokens.Create(
                fixture, now, scope: null)),
            ("token with wrong scope", AccountApiTokens.Create(
                fixture, now, scope: "openid")),
            ("token with scope prefix only", AccountApiTokens.Create(
                fixture, now, scope: "gym.api.other"))
        };

        foreach (var (scenario, token) in tokens)
        {
            var response = await AccountApiAssertions.ReadAccountAsync(host, "Bearer " + token);
            AssertAuthenticationRequired(response, scenario);
            Assert.DoesNotContain(token, response.RawBody, StringComparison.Ordinal);
            Assert.DoesNotContain(AccountApiAssertions.SeedAccountId, response.RawBody, StringComparison.Ordinal);
        }

        AssertLogsAreSafe(host, tokens.Select(item => item.Token).ToArray());
    }

    [Fact]
    public async Task RejectsValidSignatureWithSpaceSeparatedScopeOnlyWhenScopeMatchesExactly()
    {
        await fixture.ResetAndSeedAsync();
        await using var host = new AccountApiTestHost(fixture);
        var now = host.Clock.GetUtcNow();
        var accepted = AccountApiTokens.Create(fixture, now, scope: "openid gym.api offline_access");
        var missing = AccountApiTokens.Create(fixture, now, scope: "openid offline_access");

        var acceptedResponse = await AccountApiAssertions.ReadAccountAsync(host, "Bearer " + accepted);
        AccountApiAssertions.AssertSuccess(acceptedResponse);

        var missingResponse = await AccountApiAssertions.ReadAccountAsync(host, "Bearer " + missing);
        AssertAuthenticationRequired(missingResponse, "space-separated scope without gym.api");
    }

    [Fact]
    public async Task AuthenticationFailuresReturn401WithoutQueryingTheBusinessStore()
    {
        await fixture.ResetAndSeedAsync();
        await using var host = new AccountApiTestHost(
            fixture, connectionString: "Host=127.0.0.1;Port=1;Database=fictional;Timeout=1");
        var token = AccountApiTokens.Create(
            fixture, host.Clock.GetUtcNow(), issuer: "https://other-issuer.gymonefitness.test");

        var missing = await AccountApiAssertions.ReadAccountAsync(host);
        AssertAuthenticationRequired(missing, "missing header with unavailable business store");

        var invalid = await AccountApiAssertions.ReadAccountAsync(host, "Bearer " + token);
        AssertAuthenticationRequired(invalid, "wrong issuer with unavailable business store");
    }

    private static JsonDocument DecodePayload(string jwt)
    {
        var part = jwt.Split('.')[1].Replace('-', '+').Replace('_', '/');
        part += (part.Length % 4) switch
        {
            2 => "==",
            3 => "=",
            _ => string.Empty
        };
        return JsonDocument.Parse(Convert.FromBase64String(part));
    }

    private static void AssertAuthenticationRequired(AccountResponse response, string scenario)
    {
        try
        {
            AccountApiAssertions.AssertAuthenticationRequired(response);
        }
        catch (XunitException exception)
        {
            throw new XunitException($"{scenario}: {exception.Message}");
        }
    }

    private static void AssertLogsAreSafe(AccountApiTestHost host, string[] tokens)
    {
        var logs = host.EmittedLogs;
        Assert.NotEmpty(logs);
        Assert.Contains("/api/v1/account", logs, StringComparison.Ordinal);
        foreach (var token in tokens)
        {
            Assert.DoesNotContain(token, logs, StringComparison.Ordinal);
        }

        foreach (var value in new[]
                 {
                     AccountApiFixture.Issuer,
                     FictionalUserSeed.Subject,
                     AccountApiAssertions.SeedAccountId,
                     "AUTHENTICATION_REQUIRED"
                 })
        {
            Assert.DoesNotContain(value, logs, StringComparison.Ordinal);
        }
    }
}
