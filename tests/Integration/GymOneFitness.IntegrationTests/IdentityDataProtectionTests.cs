using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;

namespace GymOneFitness.IntegrationTests;

public sealed class IdentityDataProtectionTests(IdentityServerPostgresFixture fixture)
    : IClassFixture<IdentityServerPostgresFixture>
{
    [Fact]
    public async Task NonDevelopmentDataProtectionKeysPersistAcrossHostRestarts()
    {
        await fixture.ResetAsync();
        await fixture.MigrateAsync();
        using var files = new TemporaryFiles();
        var settings = files.CreateSettings();
        string protectedValue;

        await using (var host = new IdentityTestHost(fixture, settings))
        {
            using var client = host.Factory.CreateClient();
            using var response = await client.GetAsync("/health/live");
            response.EnsureSuccessStatusCode();
            var provider = host.Factory.Services.GetRequiredService<IDataProtectionProvider>();
            protectedValue = provider.CreateProtector("gym-one-test-purpose").Protect("fictional-payload");
            Assert.NotEmpty(Directory.EnumerateFiles(files.KeyDirectory));
        }

        await using (var host = new IdentityTestHost(fixture, settings))
        {
            using var client = host.Factory.CreateClient();
            using var response = await client.GetAsync("/health/live");
            response.EnsureSuccessStatusCode();
            var provider = host.Factory.Services.GetRequiredService<IDataProtectionProvider>();
            var value = provider.CreateProtector("gym-one-test-purpose").Unprotect(protectedValue);
            Assert.Equal("fictional-payload", value);
        }
    }

    [Fact]
    public async Task NonDevelopmentDataProtectionRequiresExistingAbsoluteDirectory()
    {
        await fixture.ResetAsync();
        await fixture.MigrateAsync();
        using var files = new TemporaryFiles();

        foreach (var path in new[] { null, "relative-keys", Path.Combine(files.Root, "missing-keys") })
        {
            var settings = files.CreateSettings(dataProtectionKeysPath: path);
            await using var host = new IdentityTestHost(fixture, settings);
            var failure = await Assert.ThrowsAnyAsync<Exception>(() =>
            {
                using var client = host.Factory.CreateClient();
                return Task.CompletedTask;
            });
            Assert.Contains("Auth:DataProtectionKeysPath", failure.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain("relative-keys", failure.ToString(), StringComparison.Ordinal);
        }
    }
}

internal sealed class TemporaryFiles : IDisposable
{
    private readonly string password = "fictional-test-certificate-password";

    public TemporaryFiles()
    {
        Root = Path.Combine(Path.GetTempPath(), "gym-one-dp-" + Guid.NewGuid().ToString("N"));
        KeyDirectory = Path.Combine(Root, "keys");
        CertificatePath = Path.Combine(Root, "signing.pfx");
        Directory.CreateDirectory(KeyDirectory);
        WriteSigningCertificate();
    }

    public string Root { get; }
    public string KeyDirectory { get; }
    public string CertificatePath { get; }

    public IdentityServerTestSettings CreateSettings(string? dataProtectionKeysPath) => new()
    {
        Environment = "Test",
        Issuer = "https://issuer.gymonefitness.test",
        SeedEnabled = false,
        WebRedirectUri = "https://web.gymonefitness.test/oidc/callback",
        WebPostLogoutRedirectUri = "https://web.gymonefitness.test/signed-out",
        SigningCertificatePath = CertificatePath,
        SigningCertificatePassword = password,
        DataProtectionKeysPath = dataProtectionKeysPath
    };

    public IdentityServerTestSettings CreateSettings() => CreateSettings(KeyDirectory);

    public void Dispose()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }

    private void WriteSigningCertificate()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(
            "CN=GymOneFitness Test Signing",
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(
            new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, critical: true));
        using var certificate = request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddDays(30));
        File.WriteAllBytes(CertificatePath, certificate.Export(X509ContentType.Pfx, password));
    }
}
