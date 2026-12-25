using System.Net.Http.Headers;
using System.Text;
using GymOneFitness.Users.Contracts;

namespace GymOneFitness.IntegrationTests;

[Collection(AccountApiCollection.Name)]
public sealed class AccountReadSuccessTests(AccountApiFixture fixture)
{
    [Theory]
    [InlineData("gym-mobile")]
    [InlineData("gym-web")]
    public async Task ReturnsOnlyTheStableAccountIdForEachFoundationClient(string clientId)
    {
        await fixture.ResetAndSeedAsync();
        await using var host = new AccountApiTestHost(fixture);
        var token = AccountApiTokens.Create(
            fixture, host.Clock.GetUtcNow(), clientId: clientId, arrayScope: true);

        var response = await AccountApiAssertions.ReadAccountAsync(host, $"Bearer {token}");

        AccountApiAssertions.AssertSuccess(response);
        Assert.Equal("{\"accountId\":\"" + AccountApiAssertions.SeedAccountId + "\"}", response.RawBody);
        Assert.Equal("no-store", response.CacheControl);
        Assert.DoesNotContain(token, response.RawBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ResolvesVerifiedIssuerAndSubjectAndIgnoresAccountSelectors()
    {
        await fixture.ResetAndSeedAsync();
        var secondId = "01a27100-0000-7000-8000-000000000002";
        const string secondSubject = "fictional-second-user";
        await fixture.AddUserAsync(Guid.Parse(secondId), secondSubject);
        await using var host = new AccountApiTestHost(fixture);
        var seedToken = AccountApiTokens.Create(fixture, host.Clock.GetUtcNow());

        var seedResponse = await AccountApiAssertions.ReadAccountAsync(
            host,
            $"Bearer {seedToken}",
            request =>
            {
                request.RequestUri = new Uri(
                    host.Client.BaseAddress + "api/v1/account?accountId=" + secondId + "&subject=" + secondSubject);
                request.Headers.TryAddWithoutValidation("X-Account-Id", secondId);
                request.Headers.TryAddWithoutValidation("X-Subject", secondSubject);
                request.Content = new StringContent(
                    $$"""{"accountId":"{{secondId}}","subject":"{{secondSubject}}"}""",
                    Encoding.UTF8,
                    "application/json");
            });

        AccountApiAssertions.AssertSuccess(seedResponse);
        Assert.Equal("{\"accountId\":\"" + AccountApiAssertions.SeedAccountId + "\"}", seedResponse.RawBody);

        var secondToken = AccountApiTokens.Create(
            fixture, host.Clock.GetUtcNow(), subject: secondSubject);
        var secondResponse = await AccountApiAssertions.ReadAccountAsync(
            host,
            $"Bearer {secondToken}",
            request =>
            {
                request.RequestUri = new Uri(
                    host.Client.BaseAddress + "api/v1/account?accountId=" + AccountApiAssertions.SeedAccountId);
                request.Headers.TryAddWithoutValidation("X-Account-Id", AccountApiAssertions.SeedAccountId);
                request.Content = new StringContent(
                    $$"""{"accountId":"{{AccountApiAssertions.SeedAccountId}}"}""",
                    Encoding.UTF8,
                    "application/json");
            });

        AccountApiAssertions.AssertSuccess(secondResponse, secondId);
        Assert.Equal("{\"accountId\":\"" + secondId + "\"}", secondResponse.RawBody);

        var logs = host.EmittedLogs;
        Assert.DoesNotContain(seedToken, logs, StringComparison.Ordinal);
        Assert.DoesNotContain(secondToken, logs, StringComparison.Ordinal);
        Assert.DoesNotContain(FictionalUserSeed.Subject, logs, StringComparison.Ordinal);
        Assert.DoesNotContain(secondSubject, logs, StringComparison.Ordinal);
        Assert.DoesNotContain(AccountApiAssertions.SeedAccountId, logs, StringComparison.Ordinal);
        Assert.DoesNotContain(secondId, logs, StringComparison.Ordinal);
    }
}
