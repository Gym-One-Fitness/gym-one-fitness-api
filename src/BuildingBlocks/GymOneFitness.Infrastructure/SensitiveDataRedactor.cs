using System.Globalization;
using System.Text.RegularExpressions;

namespace GymOneFitness.Infrastructure;

public static partial class SensitiveDataRedactor
{
    public const string Redacted = "[REDACTED]";

    private const string SensitiveKeys =
        "authorization|access[_-]?token|refresh[_-]?token|id[_-]?token|token|password|passwd|secret|client[_-]?secret|api[_-]?key|credential|qr(?:[_-]?code)?|health(?:[_-]?(?:data|value|record))?|message(?:[_-]?content)?|content|body|payload";

    private static readonly string[] SensitiveKeyFragments =
    [
        "authorization",
        "cookie",
        "credential",
        "password",
        "passwd",
        "secret",
        "token",
        "qr",
        "health",
        "medical",
        "message",
        "body",
        "payload",
        "reason"
    ];

    private static readonly string[] SensitiveExactKeys = ["content"];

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
        redacted = QuotedValuePattern().Replace(redacted, match =>
            match.Groups["prefix"].Value + Redacted + match.Groups["endQuote"].Value);
        return UnquotedValuePattern().Replace(redacted, match =>
            match.Groups["prefix"].Value + Redacted);
    }

    public static string Redact(string? value, IEnumerable<string> rawValues)
    {
        var redacted = Redact(value);
        foreach (var raw in rawValues.Where(item => !string.IsNullOrEmpty(item))
                     .OrderByDescending(item => item.Length))
        {
            redacted = redacted.Replace(raw, Redacted, StringComparison.Ordinal);
        }

        return redacted;
    }

    public static object? RedactValue(object? value) => value switch
    {
        null => null,
        string text => Redact(text),
        int or long or bool or decimal or float or double or Guid or DateTimeOffset or DateTime => value,
        _ => Redact(Convert.ToString(value, CultureInfo.InvariantCulture))
    };

    [GeneratedRegex(@"\bBearer\s+[A-Za-z0-9\-._~+/]+=*", RegexOptions.IgnoreCase)]
    private static partial Regex BearerPattern();

    [GeneratedRegex(@"\beyJ[A-Za-z0-9_-]*\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]*\b")]
    private static partial Regex JwtPattern();

    [GeneratedRegex(
        "(?i)(?<prefix>[\"']?(?:" + SensitiveKeys + ")[\"']?\\s*[:=]\\s*(?<quote>[\"']))(?<value>[^\"'\\r\\n]*)(?<endQuote>\\k<quote>)")]
    private static partial Regex QuotedValuePattern();

    [GeneratedRegex(
        "(?i)(?<prefix>[\"']?(?:" + SensitiveKeys + ")[\"']?\\s*[:=]\\s*)(?![\"'])(?<value>[^\\r\\n&,;}\\]]+)")]
    private static partial Regex UnquotedValuePattern();
}
