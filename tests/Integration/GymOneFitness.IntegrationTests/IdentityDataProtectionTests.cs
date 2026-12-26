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

        await using (var host = new IdentityTestHost(
            fixture, files.CreateSettings(files.KeyDirectory, files.OtherCertificatePath)))
        {
            using var client = host.Factory.CreateClient();
            using var response = await client.GetAsync("/health/live");
            response.EnsureSuccessStatusCode();
            var provider = host.Factory.Services.GetRequiredService<IDataProtectionProvider>();
            Assert.ThrowsAny<CryptographicException>(() =>
                provider.CreateProtector("gym-one-test-purpose").Unprotect(protectedValue));
        }
    }

    [Fact]
    public async Task NonDevelopmentDataProtectionRequiresExistingAbsoluteProtectedDirectory()
    {
        await fixture.ResetAsync();
        await fixture.MigrateAsync();
        using var files = new TemporaryFiles();
        var paths = new List<string?> { null, "relative-keys", Path.Combine(files.Root, "missing-keys") };
        if (!OperatingSystem.IsWindows())
        {
            var unprotected = Path.Combine(files.Root, "unprotected-keys");
            Directory.CreateDirectory(unprotected);
            File.SetUnixFileMode(
                unprotected,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                | UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
                | UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute);
            paths.Add(unprotected);
            var readOnly = Path.Combine(files.Root, "readonly-keys");
            Directory.CreateDirectory(readOnly);
            File.SetUnixFileMode(
                readOnly,
                UnixFileMode.UserRead | UnixFileMode.UserExecute
                | UnixFileMode.GroupRead | UnixFileMode.GroupExecute);
            paths.Add(readOnly);
            var writeOnly = Path.Combine(files.Root, "writeonly-keys");
            Directory.CreateDirectory(writeOnly);
            File.SetUnixFileMode(writeOnly, UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            paths.Add(writeOnly);
        }

        foreach (var path in paths)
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

        if (!OperatingSystem.IsWindows())
        {
            foreach (var path in paths)
            {
                if (path is not null
                    && path.StartsWith(files.Root, StringComparison.Ordinal)
                    && Directory.Exists(path))
                {
                    File.SetUnixFileMode(
                        path,
                        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                }
            }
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
        OtherCertificatePath = Path.Combine(Root, "other-signing.pfx");
        Directory.CreateDirectory(Root);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(
                Root,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        Directory.CreateDirectory(KeyDirectory);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(
                KeyDirectory,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        WriteSigningCertificate(CertificatePath, "CN=GymOneFitness Test Signing");
        WriteSigningCertificate(OtherCertificatePath, "CN=GymOneFitness Other Test Signing");
    }

    public string Root { get; }
    public string KeyDirectory { get; }
    public string CertificatePath { get; }
    public string OtherCertificatePath { get; }

    public IdentityServerTestSettings CreateSettings(
        string? dataProtectionKeysPath, string? signingCertificatePath = null)
    {
        return new IdentityServerTestSettings
        {
            Environment = "Test",
            Issuer = "https://issuer.gymonefitness.test",
            SeedEnabled = false,
            WebRedirectUri = "https://web.gymonefitness.test/oidc/callback",
            WebPostLogoutRedirectUri = "https://web.gymonefitness.test/signed-out",
            SigningCertificatePath = signingCertificatePath ?? CertificatePath,
            SigningCertificatePassword = password,
            DataProtectionKeysPath = dataProtectionKeysPath
        };
    }

    public IdentityServerTestSettings CreateSettings() => CreateSettings(KeyDirectory);

    public void Dispose()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }

    private void WriteSigningCertificate(string path, string subject)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(
            subject,
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(
            new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, critical: true));
        using var certificate = request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddDays(30));
        File.WriteAllBytes(path, certificate.Export(X509ContentType.Pfx, password));
    }
}
