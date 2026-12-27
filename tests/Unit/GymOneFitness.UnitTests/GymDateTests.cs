using GymOneFitness.Facilities;
using GymOneFitness.Facilities.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GymOneFitness.UnitTests;

public sealed class GymDateTests
{
    [Theory]
    [InlineData("2026-01-01T23:30:00Z", "2026-01-01")]
    [InlineData("2026-07-01T23:30:00Z", "2026-07-02")]
    public void QueryUsesTheSingleGymTimeZone(string instant, string expected)
    {
        using var provider = CreateProvider("Europe/London", DateTimeOffset.Parse(instant));
        var query = provider.GetRequiredService<IGetGymDate>();
        Assert.Equal(DateOnly.ParseExact(expected, "yyyy-MM-dd"), query.Handle());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Unknown/Zone")]
    [InlineData("GMT Standard Time")]
    public void RejectsMissingOrNonIanaTimeZone(string? timeZone)
    {
        using var provider = CreateProvider(timeZone, DateTimeOffset.UnixEpoch);
        var error = Assert.Throws<OptionsValidationException>(
            () => provider.GetRequiredService<IStartupValidator>().Validate());
        Assert.Contains("Gym:TimeZone", error.Message);
    }

    private static ServiceProvider CreateProvider(string? timeZone, DateTimeOffset now)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Gym:TimeZone"] = timeZone }).Build();

        return new ServiceCollection()
            .AddSingleton<IConfiguration>(config)
            .AddSingleton<TimeProvider>(new FixedClock(now))
            .AddFacilities()
            .BuildServiceProvider();
    }

    private sealed class FixedClock(DateTimeOffset instant) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => instant;
    }
}
