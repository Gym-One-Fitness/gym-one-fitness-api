using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace GymOneFitness.IdentityServer.Configuration;

public sealed class IdentityAuthorityOptions
{
    public const string SectionName = "Auth";

    public string Issuer { get; set; } = string.Empty;

    public string ApiScope { get; set; } = "gym.api";

    public string ApiAudience { get; set; } = "gym.api";

    public string WebClientSecret { get; set; } = string.Empty;

    public IdentityClientOptions Mobile { get; set; } = new();

    public IdentityClientOptions Web { get; set; } = new();

    public string? SigningCertificatePath { get; set; }

    public string? SigningCertificatePassword { get; set; }

    public string? DataProtectionKeysPath { get; set; }
}

public sealed class IdentityClientOptions
{
    public string ClientId { get; set; } = string.Empty;

    public string[] RedirectUris { get; set; } = [];

    public string[] PostLogoutRedirectUris { get; set; } = [];
}

public sealed class IdentitySeedOptions
{
    public const string SectionName = "Seed";

    public bool Enabled { get; set; }

    public string? Password { get; set; }
}

public sealed partial class IdentityAuthorityOptionsValidator(IHostEnvironment environment)
    : IValidateOptions<IdentityAuthorityOptions>
{
    public ValidateOptionsResult Validate(string? name, IdentityAuthorityOptions options)
    {
        var errors = new List<string>();
        if (!IsValidIssuer(options.Issuer, environment.IsDevelopment()))
        {
            errors.Add(environment.IsDevelopment()
                ? "Auth:Issuer must be an absolute HTTP or HTTPS URI without whitespace, control characters, user info, query or fragment."
                : "Auth:Issuer must be an absolute HTTPS URI without whitespace, control characters, user info, query or fragment outside Development.");
        }

        if (!IsSimpleIdentifier(options.ApiScope))
        {
            errors.Add("Auth:ApiScope must be a simple non-empty scope name.");
        }

        if (!IsSimpleIdentifier(options.ApiAudience))
        {
            errors.Add("Auth:ApiAudience must be a simple non-empty audience name.");
        }

        if (string.IsNullOrWhiteSpace(options.WebClientSecret))
        {
            errors.Add("Auth:WebClientSecret must be provided through runtime configuration.");
        }

        ValidateClient("Mobile", options.Mobile, allowNonHttpScheme: true, requireHttps: false, errors);
        ValidateClient("Web", options.Web, allowNonHttpScheme: false, requireHttps: !environment.IsDevelopment(), errors);
        if (!string.IsNullOrWhiteSpace(options.Mobile.ClientId)
            && string.Equals(options.Mobile.ClientId, options.Web.ClientId, StringComparison.Ordinal))
        {
            errors.Add("Auth:Mobile:ClientId and Auth:Web:ClientId must differ.");
        }

        if (!environment.IsDevelopment()
            && (string.IsNullOrWhiteSpace(options.SigningCertificatePath)
                || !File.Exists(options.SigningCertificatePath)))
        {
            errors.Add("Auth:SigningCertificatePath must point to a protected signing certificate outside Development.");
        }

        if (!environment.IsDevelopment())
        {
            if (!IsProtectedDirectory(options.DataProtectionKeysPath))
            {
                errors.Add("Auth:DataProtectionKeysPath must point to a protected directory outside Development.");
            }
        }
        else if (!string.IsNullOrWhiteSpace(options.DataProtectionKeysPath)
            && !IsProtectedDirectory(options.DataProtectionKeysPath))
        {
            errors.Add("Auth:DataProtectionKeysPath must point to an existing absolute directory.");
        }

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }

    private static bool IsProtectedDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) || !Directory.Exists(path))
        {
            return false;
        }

        if (!OperatingSystem.IsWindows())
        {
            try
            {
                var mode = File.GetUnixFileMode(path);
                if ((mode & (UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) != 0
                    || (mode & (UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute))
                        != (UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute))
                {
                    return false;
                }
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        var probe = Path.Combine(path, ".gymone-write-probe-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
            }

            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
        finally
        {
            try
            {
                File.Delete(probe);
            }
            catch (IOException)
            {
                // The probe is best-effort and must not mask the validation result.
            }
            catch (UnauthorizedAccessException)
            {
                // The probe is best-effort and must not mask the validation result.
            }
        }
    }

    private static void ValidateClient(
        string name, IdentityClientOptions client, bool allowNonHttpScheme, bool requireHttps, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(client.ClientId))
        {
            errors.Add($"Auth:{name}:ClientId is required.");
        }

        ValidateUris($"{name}:RedirectUris", client.RedirectUris, allowNonHttpScheme, requireHttps, errors);
        ValidateUris($"{name}:PostLogoutRedirectUris", client.PostLogoutRedirectUris, allowNonHttpScheme, requireHttps, errors);
    }

    private static void ValidateUris(
        string name, string[] values, bool allowNonHttpScheme, bool requireHttps, List<string> errors)
    {
        if (values.Length == 0)
        {
            errors.Add($"Auth:{name} must contain at least one URI.");
            return;
        }

        if (values.Distinct(StringComparer.Ordinal).Count() != values.Length)
        {
            errors.Add($"Auth:{name} must not contain duplicate URIs.");
        }

        foreach (var value in values)
        {
            if (!IsValidClientUri(value, allowNonHttpScheme, requireHttps))
            {
                errors.Add($"Auth:{name} contains an invalid URI for this environment.");
            }
        }
    }

    private static bool IsValidIssuer(string value, bool allowHttp)
    {
        if (!TryCreateCleanAbsoluteUri(value, out var uri))
        {
            return false;
        }

        return (uri.Scheme == Uri.UriSchemeHttps || (allowHttp && uri.Scheme == Uri.UriSchemeHttp))
            && string.IsNullOrEmpty(uri.UserInfo)
            && string.IsNullOrEmpty(uri.Query)
            && string.IsNullOrEmpty(uri.Fragment);
    }

    private static bool IsValidClientUri(string value, bool allowNonHttpScheme, bool requireHttps)
    {
        if (!TryCreateCleanAbsoluteUri(value, out var uri)
            || string.IsNullOrEmpty(uri.Host)
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment))
        {
            return false;
        }

        if (uri.Scheme == Uri.UriSchemeHttps)
        {
            return true;
        }

        if (uri.Scheme == Uri.UriSchemeHttp)
        {
            return !requireHttps;
        }

        return allowNonHttpScheme;
    }

    private static bool TryCreateCleanAbsoluteUri(string? value, out Uri uri)
    {
        uri = null!;
        if (string.IsNullOrWhiteSpace(value)
            || value.Any(character => char.IsWhiteSpace(character) || char.IsControl(character))
            || !Uri.TryCreate(value, UriKind.Absolute, out var parsed))
        {
            return false;
        }

        uri = parsed;
        return true;
    }

    private static bool IsSimpleIdentifier(string? value) =>
        !string.IsNullOrWhiteSpace(value) && SimpleIdentifier().IsMatch(value);

    [GeneratedRegex(@"^[A-Za-z0-9._:-]+$")]
    private static partial Regex SimpleIdentifier();
}

public sealed class IdentitySeedOptionsValidator(IHostEnvironment environment) : IValidateOptions<IdentitySeedOptions>
{
    public ValidateOptionsResult Validate(string? name, IdentitySeedOptions options)
    {
        if (!options.Enabled)
        {
            return ValidateOptionsResult.Success;
        }

        if (environment.IsProduction())
        {
            return ValidateOptionsResult.Fail("Seeding is disabled in Production.");
        }

        if (string.IsNullOrWhiteSpace(options.Password) || options.Password.Length < 15)
        {
            return ValidateOptionsResult.Fail("Seed:Password must be at least 15 characters when seeding is enabled.");
        }

        return ValidateOptionsResult.Success;
    }
}
