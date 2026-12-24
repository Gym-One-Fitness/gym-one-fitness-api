using System.Globalization;
using System.Text.RegularExpressions;

namespace GymOneFitness.Infrastructure;

public static partial class SensitiveDataRedactor
{
    public const string Redacted = "[REDACTED]";

    private const string SensitiveKeys =
        "authorization|cookie|access[_-]?tokens?|refresh[_-]?tokens?|id[_-]?tokens?|tokens?|jwt|passwords?|passwd|passcodes?|client[_-]?secrets?|secrets?|api[_-]?keys?|credential|recovery(?:[_-]?codes?)?|otp|pin(?:[_-]?codes?)?|sessions?(?:[_-]?ids?)?|authorization[_-]?codes?|auth[_-]?codes?|code[_-]?verifiers?|code[_-]?challenges?|(?<![A-Za-z0-9])code|qr(?:[_-]?codes?)?|health(?:[_-]?(?:data|values?|records?))?|message(?:[_-]?contents?)?|medical(?:[_-]?(?:data|values?|records?))?|contents?|bod(?:y|ies)|payloads?|reasons?";

    private static readonly string[] SensitiveKeyFragments =
    [
        "authorization",
        "cookie",
        "credential",
        "password",
        "passwd",
        "passcode",
        "secret",
        "token",
        "jwt",
        "recovery",
        "otp",
        "session",
        "codeverifier",
        "codechallenge",
        "authorizationcode",
        "authcode",
        "apikey",
        "qr",
        "health",
        "medical",
        "message",
        "body",
        "payload",
        "reason"
    ];

    private static readonly string[] SensitiveExactKeys = ["code", "content", "pin", "pincode"];

    public static bool IsSensitiveKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return false;
        }

        var normalized = key.Replace("_", "", StringComparison.Ordinal)
            .Replace("-", "", StringComparison.Ordinal)
            .ToLowerInvariant();
        return SensitiveExactKeys.Contains(normalized)
            || normalized.EndsWith("pin", StringComparison.Ordinal)
            || SensitiveKeyFragments.Any(normalized.Contains);
    }

    public static string Redact(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var redacted = BearerPattern().Replace(value, $"Bearer {Redacted}");
        redacted = JwtPattern().Replace(redacted, Redacted);
        return ValuePattern().Replace(redacted, ReplaceValue);
    }

    public static string Redact(string? value, IEnumerable<string> rawValues)
    {
        var redacted = value;
        foreach (var raw in rawValues.Where(item => !string.IsNullOrWhiteSpace(item))
                     .OrderByDescending(item => item.Length))
        {
            redacted = redacted?.Replace(raw, Redacted, StringComparison.Ordinal);
        }

        return Redact(redacted);
    }

    public static object? RedactValue(object? value) => value switch
    {
        null => null,
        string text => Redact(text),
        int or long or bool or decimal or float or double or Guid or DateTimeOffset or DateTime => value,
        _ => Redact(Convert.ToString(value, CultureInfo.InvariantCulture))
    };

    private static string ReplaceValue(Match match)
    {
        var prefix = match.Groups["prefix"].Value;
        if (match.Groups["double"].Success)
        {
            return prefix + "\"" + Redacted + "\"";
        }

        if (match.Groups["single"].Success)
        {
            return prefix + "'" + Redacted + "'";
        }

        return match.Groups["plain"].Success ? prefix + Redacted : match.Value;
    }

    [GeneratedRegex(@"\bBearer\s+[A-Za-z0-9\-._~+/]+=*", RegexOptions.IgnoreCase)]
    private static partial Regex BearerPattern();

    [GeneratedRegex(@"\beyJ[A-Za-z0-9_-]*\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]*\b")]
    private static partial Regex JwtPattern();

    [GeneratedRegex(
        @"(?i)(?<prefix>[""']?(?:" + SensitiveKeys + @")[""']?(?![A-Za-z0-9])\s*[:=]\s*)(?:""(?<double>(?:\\.|[^""\\\r\n])*)""|'(?<single>(?:\\.|[^'\\\r\n])*)'|(?<plain>[^\r\n]+))")]
    private static partial Regex ValuePattern();
}
