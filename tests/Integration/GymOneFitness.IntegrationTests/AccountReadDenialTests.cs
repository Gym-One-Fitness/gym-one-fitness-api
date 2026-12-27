using System.Net;
using System.Security.Claims;
using System.Text;
using GymOneFitness.Users.Contracts;
using Xunit.Sdk;

namespace GymOneFitness.IntegrationTests;

[Collection(AccountApiCollection.Name)]
public sealed class AccountReadDenialTests(AccountApiFixture fixture)
{
    [Fact]
    public async Task DeniesInvalidIdentityAndMappingStatesWithTheSame403Contract()
    {
        await fixture.ResetAndSeedAsync();
        await using var host = new AccountApiTestHost(fixture);
        var now = host.Clock.GetUtcNow();
        var usedTokens = new List<string>();
        var denials = new List<AccountResponse>();

        async Task<AccountResponse> ReadAsync(
            string scenario, string token, Action<HttpRequestMessage>? configure = null)
        {
            usedTokens.Add(token);
            var response = await AccountApiAssertions.ReadAccountAsync(
                host, "Bearer " + token, configure);
            AssertAccessDenied(response, scenario);
            Assert.DoesNotContain(AccountApiAssertions.SeedAccountId, response.RawBody, StringComparison.Ordinal);
            denials.Add(response);
            return response;
        }

        await ReadAsync(
            "identity without Customer role",
            AccountApiTokens.Create(fixture, now, role: null));
        await ReadAsync(
            "identity with a different role",
            AccountApiTokens.Create(fixture, now, role: "Trainer"));
        await ReadAsync(
            "identity with conflicting legacy role URI",
            AccountApiTokens.Create(
                fixture,
                now,
                role: "Trainer",
                additionalClaims: new Dictionary<string, string> { [ClaimTypes.Role] = "Customer" }));
        await ReadAsync(
            "identity with only legacy role URI",
            AccountApiTokens.Create(
                fixture,
                now,
                role: null,
                additionalClaims: new Dictionary<string, string> { [ClaimTypes.Role] = "Customer" }));
        await ReadAsync(
            "missing business mapping",
            AccountApiTokens.Create(fixture, now, subject: "fictional-missing-user"));

        await fixture.SetUserStatusAsync(FictionalUserSeed.Subject, UserStatus.Suspended);
        await ReadAsync(
            "suspended business mapping",
            AccountApiTokens.Create(fixture, now));

        await ReadAsync(
            "suspended mapping with cross-account selector",
            AccountApiTokens.Create(fixture, now, subject: FictionalUserSeed.Subject),
            request =>
            {
                request.RequestUri = new Uri(
                    host.Client.BaseAddress + "api/v1/account?accountId=" + AccountApiAssertions.SeedAccountId);
                request.Headers.TryAddWithoutValidation("X-Account-Id", AccountApiAssertions.SeedAccountId);
            });
        var selectedResponse = denials[^1];
        Assert.DoesNotContain(FictionalUserSeed.Subject, selectedResponse.RawBody, StringComparison.Ordinal);

        await fixture.SetUserStatusAsync(FictionalUserSeed.Subject, UserStatus.Active);
        var restoredToken = AccountApiTokens.Create(fixture, now);
        usedTokens.Add(restoredToken);
        var restored = await AccountApiAssertions.ReadAccountAsync(host, "Bearer " + restoredToken);
        AccountApiAssertions.AssertSuccess(restored);

        Assert.Equal(7, denials.Count);
        var reference = denials[0].Json;
        foreach (var denial in denials.Skip(1))
        {
            Assert.Equal(reference.GetProperty("type").GetString(), denial.Json.GetProperty("type").GetString());
            Assert.Equal(reference.GetProperty("title").GetString(), denial.Json.GetProperty("title").GetString());
            Assert.Equal(reference.GetProperty("status").GetInt32(), denial.Json.GetProperty("status").GetInt32());
            Assert.Equal(reference.GetProperty("code").GetString(), denial.Json.GetProperty("code").GetString());
            Assert.Equal(reference.GetProperty("detail").GetString(), denial.Json.GetProperty("detail").GetString());
        }

        var logs = host.EmittedLogs;
        foreach (var token in usedTokens)
        {
            Assert.DoesNotContain(token, logs, StringComparison.Ordinal);
        }

        foreach (var sensitive in new[]
                 {
                     AccountApiFixture.Issuer,
                     FictionalUserSeed.Subject,
                     AccountApiAssertions.SeedAccountId,
                     "fictional-missing-user",
                     "Customer",
                     "Trainer",
                     "ACCOUNT_ACCESS_DENIED"
                 })
        {
            Assert.DoesNotContain(sensitive, logs, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task DenialIgnoresCallerSuppliedAccountSelectorsAndRequestBodies()
    {
        await fixture.ResetAndSeedAsync();
        var otherId = "01a27100-0000-7000-8000-000000000002";
        await fixture.AddUserAsync(Guid.Parse(otherId), "fictional-other-user");
        await using var host = new AccountApiTestHost(fixture);
        var token = AccountApiTokens.Create(fixture, host.Clock.GetUtcNow(), role: null);

        var response = await AccountApiAssertions.ReadAccountAsync(
            host,
            "Bearer " + token,
            request =>
            {
                request.RequestUri = new Uri(
                    host.Client.BaseAddress + "api/v1/account?accountId=" + otherId + "&subject=fictional-other-user");
                request.Headers.TryAddWithoutValidation("X-Account-Id", otherId);
                request.Headers.TryAddWithoutValidation("X-Subject", "fictional-other-user");
                request.Content = new StringContent(
                    $$"""{"accountId":"{{otherId}}","subject":"fictional-other-user"}""",
                    Encoding.UTF8,
                    "application/json");
            });

        AssertAccessDenied(response, "denied token with selectors");
        Assert.DoesNotContain(otherId, response.RawBody, StringComparison.Ordinal);
        Assert.DoesNotContain("fictional-other-user", response.RawBody, StringComparison.Ordinal);
        Assert.DoesNotContain(token, host.EmittedLogs, StringComparison.Ordinal);
        Assert.DoesNotContain("fictional-other-user", host.EmittedLogs, StringComparison.Ordinal);
    }

    private static void AssertAccessDenied(AccountResponse response, string scenario)
    {
        try
        {
            AccountApiAssertions.AssertAccessDenied(response);
        }
        catch (XunitException exception)
        {
            throw new XunitException($"{scenario}: {exception.Message}");
        }
    }
}
