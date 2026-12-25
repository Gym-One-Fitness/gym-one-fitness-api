using System.Net;
using System.Text.Json;
using Xunit;

namespace GymOneFitness.IntegrationTests;

internal sealed record AccountResponse(
    HttpStatusCode Status,
    string? MediaType,
    string CacheControl,
    string WwwAuthenticate,
    string RawBody,
    JsonElement Json);

internal static class AccountApiAssertions
{
    public const string SeedAccountId = "01a27100-0000-7000-8000-000000000001";

    public static async Task<AccountResponse> ReadAccountAsync(
        AccountApiTestHost host,
        string? authorization = null,
        Action<HttpRequestMessage>? configure = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/account");
        if (authorization is not null)
        {
            request.Headers.TryAddWithoutValidation("Authorization", authorization);
        }

        configure?.Invoke(request);
        using var response = await host.Client.SendAsync(request);
        var raw = await response.Content.ReadAsStringAsync();
        JsonElement json;
        try
        {
            using var document = JsonDocument.Parse(raw);
            json = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            json = default;
        }

        return new AccountResponse(
            response.StatusCode,
            response.Content.Headers.ContentType?.MediaType,
            string.Join(",", response.Headers.TryGetValues("Cache-Control", out var cache)
                ? cache
                : []),
            string.Join(",", response.Headers.TryGetValues("WWW-Authenticate", out var challenge)
                ? challenge
                : []),
            raw,
            json);
    }

    public static void AssertSuccess(AccountResponse response, string expectedAccountId = SeedAccountId)
    {
        Assert.Equal(HttpStatusCode.OK, response.Status);
        Assert.Equal("application/json", response.MediaType);
        Assert.Equal("no-store", response.CacheControl);
        Assert.Empty(response.WwwAuthenticate);
        Assert.True(response.Json.TryGetProperty("accountId", out var accountId));
        Assert.Equal(expectedAccountId, accountId.GetString());
        Assert.Single(response.Json.EnumerateObject());
    }

    public static void AssertAuthenticationRequired(AccountResponse response)
    {
        AssertProblem(
            response,
            HttpStatusCode.Unauthorized,
            "https://api.gymonefitness.co.uk/errors/authentication-required",
            "Sign-in required",
            "AUTHENTICATION_REQUIRED",
            "Sign in to view your account.");
        Assert.Equal("Bearer", response.WwwAuthenticate);
    }

    public static void AssertAccessDenied(AccountResponse response)
    {
        AssertProblem(
            response,
            HttpStatusCode.Forbidden,
            "https://api.gymonefitness.co.uk/errors/account-access-denied",
            "Access denied",
            "ACCOUNT_ACCESS_DENIED",
            "You do not have permission to view this account.");
        Assert.Empty(response.WwwAuthenticate);
    }

    private static void AssertProblem(
        AccountResponse response,
        HttpStatusCode status,
        string type,
        string title,
        string code,
        string detail)
    {
        Assert.Equal(status, response.Status);
        Assert.Equal("application/problem+json", response.MediaType);
        Assert.Equal("no-store", response.CacheControl);
        Assert.Equal(type, response.Json.GetProperty("type").GetString());
        Assert.Equal(title, response.Json.GetProperty("title").GetString());
        Assert.Equal((int)status, response.Json.GetProperty("status").GetInt32());
        Assert.Equal(code, response.Json.GetProperty("code").GetString());
        Assert.Equal(detail, response.Json.GetProperty("detail").GetString());
        Assert.False(string.IsNullOrWhiteSpace(response.Json.GetProperty("traceId").GetString()));
        Assert.Equal(6, response.Json.EnumerateObject().Count());
        Assert.DoesNotContain("instance", response.Json.EnumerateObject().Select(property => property.Name));
    }
}
