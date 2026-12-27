using System.Net;
using System.Text.Json;
using GymOneFitness.Infrastructure;
using GymOneFitness.Presentation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GymOneFitness.FunctionalTests;

public sealed class ProblemDetailsTests
{
    private const string FictionalToken = "fictional-log-secret";
    private const string FictionalQr = "fictional-qr-123";

    [Fact]
    public async Task ExpectedFailuresReturnSafeProblemDetailsWithStableCodesAndTraceIds()
    {
        await using var host = await ProblemHost.StartAsync();

        var invalid = await host.SendProblemAsync(HttpMethod.Get, "/invalid");
        AssertProblem(invalid, HttpStatusCode.BadRequest, "INVALID_REQUEST", "Invalid request",
            "The fictional request has an invalid value.");

        var validation = await host.SendProblemAsync(HttpMethod.Get, "/validation");
        AssertProblem(validation, HttpStatusCode.UnprocessableEntity, "VALIDATION_FAILED", "Validation failed",
            "The fictional date must be in the future.");

        var authentication = await host.SendProblemAsync(HttpMethod.Get, "/authentication");
        AssertProblem(authentication, HttpStatusCode.Unauthorized, "AUTHENTICATION_REQUIRED",
            "Authentication required", "Sign in to continue.");
        Assert.Equal("Bearer", authentication.WwwAuthenticate);

        var denied = await host.SendProblemAsync(HttpMethod.Get, "/denied");
        AssertProblem(denied, HttpStatusCode.Forbidden, "ACCOUNT_ACCESS_DENIED", "Access denied",
            "You do not have permission to perform this action.");

        var missingRecord = await host.SendProblemAsync(HttpMethod.Get, "/missing-record");
        AssertProblem(missingRecord, HttpStatusCode.NotFound, "RESOURCE_NOT_FOUND", "Not found",
            "The requested resource was not found.");

        var conflict = await host.SendProblemAsync(HttpMethod.Get, "/conflict");
        AssertProblem(conflict, HttpStatusCode.Conflict, "BOOKING_SESSION_FULL", "Session is full",
            "There are no remaining places for this session.");

        var unknown = await host.SendProblemAsync(HttpMethod.Get, "/missing-route");
        AssertProblem(unknown, HttpStatusCode.NotFound, "RESOURCE_NOT_FOUND", "Not found",
            "The requested resource was not found.");

        var method = await host.SendProblemAsync(HttpMethod.Post, "/validation");
        AssertProblem(method, HttpStatusCode.MethodNotAllowed, "METHOD_NOT_ALLOWED", "Method not allowed",
            "The request method is not allowed for this resource.");

        var ok = await host.Client.GetAsync("/ok");
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal("application/json", ok.Content.Headers.ContentType?.MediaType);
        Assert.Contains("\"status\":\"ok\"", await ok.Content.ReadAsStringAsync());

        var query = await host.Client.GetAsync("/ok?token=fictional-query-secret&qr=fictional-qr-999");
        Assert.Equal(HttpStatusCode.OK, query.StatusCode);
        Assert.DoesNotContain("fictional-query-secret", host.Logs.ToString());
        Assert.DoesNotContain("fictional-qr-999", host.Logs.ToString());
        Assert.DoesNotContain("fictional", host.Logs.ToString());
    }

    [Fact]
    public async Task DeliberateFailureReturnsSafeProblemDetailsAndMatchingRedactedLog()
    {
        await using var host = await ProblemHost.StartAsync();

        var result = await host.SendProblemAsync(HttpMethod.Get, "/failure");
        AssertProblem(result, HttpStatusCode.InternalServerError, "INTERNAL_ERROR", "Internal server error",
            "An unexpected error occurred.");
        Assert.False(result.Root.TryGetProperty("exception", out _));
        Assert.False(result.Root.TryGetProperty("stackTrace", out _));
        Assert.DoesNotContain("InvalidOperationException", result.Raw);
        Assert.DoesNotContain("   at ", result.Raw);

        var traceId = result.Root.GetProperty("traceId").GetString();
        Assert.False(string.IsNullOrWhiteSpace(traceId));
        var logs = host.Logs.ToString();
        Assert.DoesNotContain(FictionalToken, logs);
        Assert.DoesNotContain(FictionalQr, logs);
        Assert.DoesNotContain("120/80", logs);

        var matching = ParseLogs(logs)
            .Where(entry => entry.TryGetProperty("traceId", out var value) && value.GetString() == traceId)
            .ToArray();
        Assert.Contains(matching, entry =>
            entry.GetProperty("level").GetString() == "Error"
            && entry.GetProperty("exception").GetProperty("type").GetString() == "System.InvalidOperationException"
            && entry.GetProperty("exception").GetProperty("stackTrace").GetString()!.Length > 0);
        Assert.Contains(matching, entry =>
            entry.TryGetProperty("fields", out var fields)
            && fields.TryGetProperty("StatusCode", out var status)
            && status.GetInt32() == 500);
        Assert.Contains(matching, entry =>
            entry.TryGetProperty("fields", out var fields)
            && fields.TryGetProperty("ExceptionType", out var type)
            && type.GetString() == "System.InvalidOperationException");
    }

    [Fact]
    public async Task ApiWorkerAndIdentityHostsReturnProblemDetailsForUnknownRoutes()
    {
        await using var apiFactory = new WebApplicationFactory<Api.Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Gym:TimeZone"] = "Europe/London",
                    ["Auth:Issuer"] = "https://issuer.gymonefitness.test"
                })));
        using var apiClient = apiFactory.CreateClient();
        using var apiResponse = await apiClient.GetAsync("/missing-api-route");
        Assert.Equal(HttpStatusCode.NotFound, apiResponse.StatusCode);
        Assert.Equal("application/problem+json", apiResponse.Content.Headers.ContentType?.MediaType);
        using (var apiDocument = JsonDocument.Parse(await apiResponse.Content.ReadAsStringAsync()))
        {
            Assert.Equal("RESOURCE_NOT_FOUND", apiDocument.RootElement.GetProperty("code").GetString());
            Assert.False(string.IsNullOrWhiteSpace(apiDocument.RootElement.GetProperty("traceId").GetString()));
        }

        await using var workerFactory = new WebApplicationFactory<Worker.Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Gym:TimeZone"] = "Europe/London"
                })));
        using var workerClient = workerFactory.CreateClient();
        using var workerResponse = await workerClient.GetAsync("/missing-worker-route");
        Assert.Equal(HttpStatusCode.NotFound, workerResponse.StatusCode);
        Assert.Equal("application/problem+json", workerResponse.Content.Headers.ContentType?.MediaType);
        using var workerDocument = JsonDocument.Parse(await workerResponse.Content.ReadAsStringAsync());
        Assert.Equal("RESOURCE_NOT_FOUND", workerDocument.RootElement.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(workerDocument.RootElement.GetProperty("traceId").GetString()));

        await using var identityFactory = new WebApplicationFactory<IdentityServer.Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Auth:WebClientSecret"] = "fictional-test-web-client-secret"
                })));
        using var identityClient = identityFactory.CreateClient();
        using var identityResponse = await identityClient.GetAsync("/missing-identity-route");
        Assert.Equal(HttpStatusCode.NotFound, identityResponse.StatusCode);
        Assert.Equal("application/problem+json", identityResponse.Content.Headers.ContentType?.MediaType);
        using var identityDocument = JsonDocument.Parse(await identityResponse.Content.ReadAsStringAsync());
        Assert.Equal("RESOURCE_NOT_FOUND", identityDocument.RootElement.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(identityDocument.RootElement.GetProperty("traceId").GetString()));
    }

    private static void AssertProblem(
        ProblemResult result, HttpStatusCode expectedStatus, string expectedCode, string expectedTitle, string expectedDetail)
    {
        Assert.Equal(expectedStatus, result.Status);
        Assert.Equal("application/problem+json", result.MediaType);
        Assert.Equal(expectedCode, result.Root.GetProperty("code").GetString());
        Assert.Equal(expectedTitle, result.Root.GetProperty("title").GetString());
        Assert.Equal(expectedDetail, result.Root.GetProperty("detail").GetString());
        Assert.Equal((int)expectedStatus, result.Root.GetProperty("status").GetInt32());
        Assert.StartsWith("https://api.gymonefitness.co.uk/errors/", result.Root.GetProperty("type").GetString());
        Assert.False(string.IsNullOrWhiteSpace(result.Root.GetProperty("traceId").GetString()));
        Assert.DoesNotContain("Exception", result.Raw);
        Assert.DoesNotContain(" at ", result.Raw);
    }

    private static JsonElement[] ParseLogs(string logs) =>
        logs.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line =>
            {
                using var document = JsonDocument.Parse(line);
                return document.RootElement.Clone();
            })
            .ToArray();

    private sealed record ProblemResult(
        HttpStatusCode Status, string? MediaType, string? WwwAuthenticate, JsonElement Root, string Raw);

    private sealed class ProblemHost(WebApplication app, HttpClient client, StringWriter logs) : IAsyncDisposable
    {
        public HttpClient Client { get; } = client;

        public StringWriter Logs { get; } = logs;

        public static async Task<ProblemHost> StartAsync()
        {
            var logs = new StringWriter();
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                EnvironmentName = Environments.Development
            });
            builder.WebHost.UseTestServer();
            builder.Logging.AddRedactedStructuredLogging(logs, new FixedTimeProvider());
            builder.Services.AddApiProblemDetails();
            builder.Services.AddFoundationAuditTrail();

            var app = builder.Build();
            app.UseApiProblemDetails();
            app.MapGet("/invalid", () =>
            {
                throw new InvalidRequestException("The fictional request has an invalid value.");
            });
            app.MapGet("/validation", () =>
            {
                throw new ValidationException("The fictional date must be in the future.");
            });
            app.MapGet("/authentication", () =>
            {
                throw new AuthenticationRequiredException();
            });
            app.MapGet("/denied", () =>
            {
                throw new AccessDeniedException();
            });
            app.MapGet("/missing-record", () =>
            {
                throw new ResourceNotFoundException();
            });
            app.MapGet("/conflict", () =>
            {
                throw new ConflictException(
                    "There are no remaining places for this session.", "BOOKING_SESSION_FULL", "Session is full");
            });
            app.MapGet("/failure", () =>
            {
                throw new InvalidOperationException(
                    $"Fictional failure token={FictionalToken} qr={FictionalQr} health=120/80 message=private");
            });
            app.MapGet("/ok", () => Results.Ok(new { status = "ok" }));

            await app.StartAsync();
            return new ProblemHost(app, app.GetTestClient(), logs);
        }

        public async Task<ProblemResult> SendProblemAsync(HttpMethod method, string path)
        {
            using var request = new HttpRequestMessage(method, path);
            using var response = await Client.SendAsync(request);
            var raw = await response.Content.ReadAsStringAsync();
            using var document = JsonDocument.Parse(raw);
            return new ProblemResult(
                response.StatusCode,
                response.Content.Headers.ContentType?.MediaType,
                response.Headers.WwwAuthenticate.ToString(),
                document.RootElement.Clone(),
                raw);
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }

    private sealed class FixedTimeProvider : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 24, 9, 30, 0, TimeSpan.Zero);
    }
}
