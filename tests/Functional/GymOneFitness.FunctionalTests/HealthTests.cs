using System.Net;
using GymOneFitness.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GymOneFitness.FunctionalTests;

public sealed class ApiHealthTests() : HealthTests<Api.Program>("Business");
public sealed class IdentityHealthTests() : HealthTests<IdentityServer.Program>("Identity");
public sealed class WorkerHealthTests() : HealthTests<Worker.Program>("Worker");

public abstract class HealthTests<THost>(string database) where THost : class
{
    private WebApplicationFactory<THost> CreateHost(string? connectionString) =>
        new WebApplicationFactory<THost>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Gym:TimeZone"] = "Europe/London",
                    ["Auth:Issuer"] = "https://issuer.gymonefitness.test",
                    ["Auth:WebClientSecret"] = "fictional-health-test-web-secret",
                    ["ConnectionStrings:Business"] = "wrong-store",
                    ["ConnectionStrings:Worker"] = "wrong-store",
                    ["ConnectionStrings:Identity"] = "wrong-store",
                    [$"ConnectionStrings:{database}"] = connectionString
                })));

    [Theory]
    [InlineData(null)]
    [InlineData("Host=127.0.0.1;Port=1;Database=fictional;Timeout=1")]
    public async Task MissingOrUnavailableStoreOnlyAffectsReadiness(string? connectionString)
    {
        await using var host = CreateHost(connectionString);
        using var client = host.CreateClient();
        using var ready = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
        Assert.Equal("Unhealthy", await ready.Content.ReadAsStringAsync());
        Assert.True(ready.Headers.CacheControl?.NoStore);

        using var live = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal("Healthy", await live.Content.ReadAsStringAsync());
    }
}

public sealed class DatabaseConfigurationTests
{
    [Theory]
    [InlineData("Host=fictional")]
    [InlineData("fictional-invalid-setting")]
    [InlineData("Host=localhost;Database=sample;Port=fictional")]
    public async Task InvalidConfigurationFailsStartupWithoutEchoingValues(string value)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration["ConnectionStrings:Test"] = value;
        builder.Services.AddHostHealth("Test");
        using var host = builder.Build();

        var error = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync());
        Assert.Contains("ConnectionStrings:Test", error.Message);
        Assert.DoesNotContain("fictional", error.ToString());
    }
}
