using System.Net;
using System.Text.Json;
using GymOneFitness.Users.Contracts;

namespace GymOneFitness.IntegrationTests;

[Collection(AccountApiCollection.Name)]
public sealed class AccountContractConformanceTests(AccountApiFixture fixture)
{
    private const string CanonicalRevision = "3df17fe32503405dbd25476b939d71742e11cf6c";

    [Fact]
    public async Task EmittedOpenApiExactlyMatchesThePinnedCanonicalContract()
    {
        await using var host = new AccountApiTestHost(fixture);

        using var response = await host.Client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        using var emitted = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        using var canonical = JsonDocument.Parse(await File.ReadAllTextAsync(CanonicalFixturePath()));

        AssertJsonEquivalent(canonical.RootElement, emitted.RootElement, "$");
        Assert.Equal("3.1.0", emitted.RootElement.GetProperty("openapi").GetString());
        Assert.Equal("getCurrentAccount", emitted.RootElement
            .GetProperty("paths").GetProperty("/api/v1/account").GetProperty("get")
            .GetProperty("operationId").GetString());
    }

    [Fact]
    public async Task RuntimeResponsesMatchThePinnedContractSchemasHeadersAndExamples()
    {
        await fixture.ResetAndSeedAsync();
        await using var host = new AccountApiTestHost(fixture);
        using var canonical = JsonDocument.Parse(await File.ReadAllTextAsync(CanonicalFixturePath()));
        var root = canonical.RootElement;
        var operation = root.GetProperty("paths").GetProperty("/api/v1/account").GetProperty("get");
        Assert.Equal(40, CanonicalRevision.Length);
        Assert.Equal(
            ["200", "401", "403"],
            operation.GetProperty("responses").EnumerateObject().Select(property => property.Name).Order().ToArray());
        Assert.False(operation.TryGetProperty("requestBody", out _));
        Assert.False(operation.TryGetProperty("parameters", out _));

        var validToken = AccountApiTokens.Create(fixture, host.Clock.GetUtcNow());
        var success = await AccountApiAssertions.ReadAccountAsync(host, "Bearer " + validToken);
        AssertResponseMatchesContract(root, "200", success);

        var unauthorized = await AccountApiAssertions.ReadAccountAsync(host);
        AssertResponseMatchesContract(root, "401", unauthorized);

        var deniedToken = AccountApiTokens.Create(fixture, host.Clock.GetUtcNow(), role: null);
        var denied = await AccountApiAssertions.ReadAccountAsync(host, "Bearer " + deniedToken);
        AssertResponseMatchesContract(root, "403", denied);

        Assert.Equal("no-store", root.GetProperty("components").GetProperty("headers")
            .GetProperty("NoStore").GetProperty("schema").GetProperty("const").GetString());
    }

    private static void AssertResponseMatchesContract(JsonElement contract, string status, AccountResponse response)
    {
        var expected = contract.GetProperty("paths").GetProperty("/api/v1/account").GetProperty("get")
            .GetProperty("responses").GetProperty(status);
        var expectedStatus = int.Parse(status, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal((HttpStatusCode)expectedStatus, response.Status);

        var content = expected.GetProperty("content");
        var mediaType = Assert.Single(content.EnumerateObject());
        Assert.Equal(mediaType.Name, response.MediaType);

        var expectedHeaders = expected.GetProperty("headers");
        Assert.Equal(
            "#/components/headers/NoStore",
            expectedHeaders.GetProperty("Cache-Control").GetProperty("$ref").GetString());
        Assert.Equal("no-store", response.CacheControl);
        if (status == "401")
        {
            Assert.Equal("Bearer", expectedHeaders.GetProperty("WWW-Authenticate")
                .GetProperty("schema").GetProperty("const").GetString());
            Assert.Equal("Bearer", response.WwwAuthenticate);
        }
        else
        {
            Assert.False(expectedHeaders.TryGetProperty("WWW-Authenticate", out _));
            Assert.Empty(response.WwwAuthenticate);
        }

        var example = mediaType.Value.GetProperty("example");
        if (status == "200")
        {
            var accountSchema = contract.GetProperty("components").GetProperty("schemas").GetProperty("CurrentAccount");
            Assert.False(accountSchema.GetProperty("additionalProperties").GetBoolean());
            Assert.Equal(1, accountSchema.GetProperty("maxProperties").GetInt32());
            Assert.Equal(
                new[] { "accountId" },
                accountSchema.GetProperty("required").EnumerateArray().Select(x => x.GetString()!).ToArray());
            Assert.Equal(
                new[] { "accountId" },
                response.Json.EnumerateObject().Select(x => x.Name).ToArray());
            Assert.Equal(example.GetProperty("accountId").GetString(), response.Json.GetProperty("accountId").GetString());
            Assert.True(Guid.TryParse(response.Json.GetProperty("accountId").GetString(), out _));
            return;
        }

        var problem = contract.GetProperty("components").GetProperty("schemas").GetProperty("ProblemDetails");
        var overrideSchema = contract.GetProperty("components").GetProperty("schemas")
            .GetProperty(status == "401" ? "AuthenticationRequired" : "AccountAccessDenied")
            .GetProperty("allOf")[1].GetProperty("properties");
        var expectedFields = problem.GetProperty("required").EnumerateArray().Select(x => x.GetString()!).ToArray();
        Assert.Equal(expectedFields.Order().ToArray(), response.Json.EnumerateObject().Select(x => x.Name).Order().ToArray());
        Assert.False(problem.GetProperty("additionalProperties").GetBoolean());
        Assert.Equal(expectedFields.Length, response.Json.EnumerateObject().Count());

        Assert.Equal(example.GetProperty("type").GetString(), response.Json.GetProperty("type").GetString());
        Assert.Equal(example.GetProperty("title").GetString(), response.Json.GetProperty("title").GetString());
        Assert.Equal(example.GetProperty("status").GetInt32(), response.Json.GetProperty("status").GetInt32());
        Assert.Equal(example.GetProperty("code").GetString(), response.Json.GetProperty("code").GetString());
        Assert.Equal(example.GetProperty("detail").GetString(), response.Json.GetProperty("detail").GetString());
        Assert.True(Uri.TryCreate(response.Json.GetProperty("type").GetString(), UriKind.Absolute, out _));
        Assert.Equal(overrideSchema.GetProperty("type").GetProperty("const").GetString(),
            response.Json.GetProperty("type").GetString());
        Assert.Equal(overrideSchema.GetProperty("status").GetProperty("const").GetInt32(),
            response.Json.GetProperty("status").GetInt32());
        Assert.Equal(overrideSchema.GetProperty("code").GetProperty("const").GetString(),
            response.Json.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(response.Json.GetProperty("traceId").GetString()));
        Assert.NotEqual(example.GetProperty("traceId").GetString(), response.Json.GetProperty("traceId").GetString());
    }

    private static string CanonicalFixturePath() =>
        Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "openapi-3df17fe32503405dbd25476b939d71742e11cf6c.json");

    private static void AssertJsonEquivalent(JsonElement expected, JsonElement actual, string path)
    {
        Assert.True(expected.ValueKind == actual.ValueKind, $"{path}: kind {expected.ValueKind} != {actual.ValueKind}");
        switch (expected.ValueKind)
        {
            case JsonValueKind.Object:
                var expectedProperties = expected.EnumerateObject().ToDictionary(property => property.Name);
                var actualProperties = actual.EnumerateObject().ToDictionary(property => property.Name);
                Assert.True(
                    expectedProperties.Keys.Order().SequenceEqual(actualProperties.Keys.Order()),
                    $"{path}: properties [{string.Join(",", expectedProperties.Keys)}] != [{string.Join(",", actualProperties.Keys)}]");
                foreach (var property in expectedProperties)
                {
                    AssertJsonEquivalent(
                        property.Value.Value,
                        actualProperties[property.Key].Value,
                        $"{path}.{property.Key}");
                }

                break;
            case JsonValueKind.Array:
                var expectedItems = expected.EnumerateArray().ToArray();
                var actualItems = actual.EnumerateArray().ToArray();
                Assert.True(expectedItems.Length == actualItems.Length, $"{path}: array length differs");
                for (var index = 0; index < expectedItems.Length; index++)
                {
                    AssertJsonEquivalent(expectedItems[index], actualItems[index], $"{path}[{index}]");
                }

                break;
            default:
                Assert.True(expected.GetRawText() == actual.GetRawText(),
                    $"{path}: {expected.GetRawText()} != {actual.GetRawText()}");
                break;
        }
    }
}
