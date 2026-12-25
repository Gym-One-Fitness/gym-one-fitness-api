using GymOneFitness.Api.Authentication;
using GymOneFitness.Facilities;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xunit;

namespace GymOneFitness.FunctionalTests;

public sealed class ApiAuthenticationConfigurationTests
{
    [Theory]
    [InlineData("Development", "http://localhost:5101", false)]
    [InlineData("Production", "https://issuer.gymonefitness.test", true)]
    public async Task ValidAuthorityConfiguresJwtBearerValidation(
        string environment, string issuer, bool requireHttpsMetadata)
    {
        var builder = CreateBuilder(environment, new Dictionary<string, string?>
        {
            ["Auth:Issuer"] = issuer
        });
        using var host = builder.Build();
        await host.StartAsync();

        var options = host.Services
            .GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(JwtBearerDefaults.AuthenticationScheme);
        Assert.Equal(issuer, options.Authority);
        Assert.Equal($"{issuer.TrimEnd('/')}/.well-known/openid-configuration", options.MetadataAddress);
        Assert.Equal(requireHttpsMetadata, options.RequireHttpsMetadata);
        Assert.False(options.IncludeErrorDetails);
        Assert.False(options.MapInboundClaims);
        Assert.False(options.SaveToken);

        var validation = options.TokenValidationParameters;
        Assert.True(validation.ValidateIssuerSigningKey);
        Assert.True(validation.ValidateIssuer);
        Assert.Equal(issuer, validation.ValidIssuer);
        Assert.True(validation.ValidateAudience);
        Assert.Equal("gym.api", validation.ValidAudience);
        Assert.True(validation.ValidateLifetime);
        Assert.True(validation.RequireExpirationTime);
        Assert.True(validation.RequireSignedTokens);
        Assert.Equal(TimeSpan.Zero, validation.ClockSkew);
        Assert.Equal("role", validation.RoleClaimType);
        Assert.Equal("sub", validation.NameClaimType);
        await host.StopAsync();
    }

    [Theory]
    [InlineData("Development", "http://identity:8080/.well-known/openid-configuration", "http://localhost:5101")]
    [InlineData("Production", "https://identity.internal/.well-known/openid-configuration", "https://issuer.gymonefitness.test")]
    public async Task ExplicitMetadataAddressSeparatesDiscoveryFromIssuer(
        string environment, string metadataAddress, string issuer)
    {
        var builder = CreateBuilder(environment, new Dictionary<string, string?>
        {
            ["Auth:Issuer"] = issuer,
            ["Auth:MetadataAddress"] = metadataAddress
        });
        using var host = builder.Build();
        await host.StartAsync();

        var options = host.Services
            .GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(JwtBearerDefaults.AuthenticationScheme);
        Assert.Equal(issuer, options.Authority);
        Assert.Equal(metadataAddress, options.MetadataAddress);
        Assert.Equal(issuer, options.TokenValidationParameters.ValidIssuer);
        await host.StopAsync();
    }

    [Theory]
    [InlineData("Development", "Auth:Issuer", "", "Auth:Issuer")]
    [InlineData("Development", "Auth:Issuer", "relative-issuer", "Auth:Issuer")]
    [InlineData("Development", "Auth:Issuer", "ftp://issuer.gymonefitness.test", "Auth:Issuer")]
    [InlineData("Development", "Auth:Issuer", " https://issuer.gymonefitness.test", "Auth:Issuer")]
    [InlineData("Development", "Auth:Issuer", "https://user@issuer.gymonefitness.test", "Auth:Issuer")]
    [InlineData("Development", "Auth:Issuer", "https://issuer.gymonefitness.test?tenant=1", "Auth:Issuer")]
    [InlineData("Development", "Auth:Issuer", "https://issuer.gymonefitness.test#fragment", "Auth:Issuer")]
    [InlineData("Production", "Auth:Issuer", "http://issuer.gymonefitness.test", "Auth:Issuer")]
    [InlineData("Development", "Auth:ApiScope", "bad scope", "Auth:ApiScope")]
    [InlineData("Development", "Auth:ApiScope", "", "Auth:ApiScope")]
    [InlineData("Development", "Auth:ApiAudience", "bad/audience", "Auth:ApiAudience")]
    [InlineData("Development", "Auth:ApiAudience", " ", "Auth:ApiAudience")]
    [InlineData("Development", "Auth:MetadataAddress", "metadata-relative", "Auth:MetadataAddress")]
    [InlineData("Development", "Auth:MetadataAddress", "ftp://identity.gymonefitness.test/.well-known/openid-configuration", "Auth:MetadataAddress")]
    [InlineData("Development", "Auth:MetadataAddress", "http://user@identity.gymonefitness.test/.well-known/openid-configuration", "Auth:MetadataAddress")]
    [InlineData("Development", "Auth:MetadataAddress", "http://identity.gymonefitness.test/.well-known/openid-configuration?tenant=meta", "Auth:MetadataAddress")]
    [InlineData("Production", "Auth:MetadataAddress", "http://identity:8080/.well-known/openid-configuration", "Auth:MetadataAddress")]
    public async Task InvalidAuthorityConfigurationFailsStartupWithoutEchoingValues(
        string environment, string key, string value, string expectedMessage)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Auth:Issuer"] = "https://issuer.gymonefitness.test",
            ["Auth:ApiScope"] = "gym.api",
            ["Auth:ApiAudience"] = "gym.api"
        };
        settings[key] = value;
        var builder = CreateBuilder(environment, settings);
        using var host = builder.Build();

        var exception = await Record.ExceptionAsync(() => host.StartAsync());

        Assert.NotNull(exception);
        Assert.Contains(expectedMessage, exception.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("fictional", exception.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("relative-issuer", exception.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("tenant=1", exception.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("bad/audience", exception.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("metadata-relative", exception.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("tenant=meta", exception.ToString(), StringComparison.Ordinal);
    }

    private static HostApplicationBuilder CreateBuilder(
        string environment, Dictionary<string, string?> settings)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            EnvironmentName = environment
        });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Gym:TimeZone"] = "Europe/London"
        });
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddFacilities();
        builder.Services.AddRouting();
        builder.Services.AddApiAuthentication(builder.Configuration);
        return builder;
    }
}
