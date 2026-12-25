using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace GymOneFitness.Api.Configuration;

internal sealed class ApiAuthenticationOptions
{
    public const string SectionName = "Auth";

    public string Issuer { get; set; } = string.Empty;

    public string ApiScope { get; set; } = "gym.api";

    public string ApiAudience { get; set; } = "gym.api";

    public string? MetadataAddress { get; set; }
}

internal sealed partial class ApiAuthenticationOptionsValidator(IHostEnvironment environment)
    : IValidateOptions<ApiAuthenticationOptions>
{
    public ValidateOptionsResult Validate(string? name, ApiAuthenticationOptions options)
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

        if (!string.IsNullOrWhiteSpace(options.MetadataAddress)
            && !IsValidAbsoluteUri(options.MetadataAddress, environment.IsDevelopment()))
        {
            errors.Add(environment.IsDevelopment()
                ? "Auth:MetadataAddress must be an absolute HTTP or HTTPS URI without whitespace, control characters, user info, query or fragment."
                : "Auth:MetadataAddress must be an absolute HTTPS URI without whitespace, control characters, user info, query or fragment outside Development.");
        }

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }

    private static bool IsValidIssuer(string? value, bool allowHttp) =>
        IsValidAbsoluteUri(value, allowHttp);

    private static bool IsValidAbsoluteUri(string? value, bool allowHttp)
    {
        if (string.IsNullOrWhiteSpace(value)
            || value.Any(character => char.IsWhiteSpace(character) || char.IsControl(character))
            || !Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || string.IsNullOrEmpty(uri.Host))
        {
            return false;
        }

        return (uri.Scheme == Uri.UriSchemeHttps || (allowHttp && uri.Scheme == Uri.UriSchemeHttp))
            && string.IsNullOrEmpty(uri.UserInfo)
            && string.IsNullOrEmpty(uri.Query)
            && string.IsNullOrEmpty(uri.Fragment);
    }

    private static bool IsSimpleIdentifier(string? value) =>
        !string.IsNullOrWhiteSpace(value) && SimpleIdentifier().IsMatch(value);

    [GeneratedRegex(@"^[A-Za-z0-9._:-]+$")]
    private static partial Regex SimpleIdentifier();
}
