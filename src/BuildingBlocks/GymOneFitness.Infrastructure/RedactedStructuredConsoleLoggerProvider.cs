using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace GymOneFitness.Infrastructure;

public sealed class RedactedStructuredConsoleLoggerProvider : ILoggerProvider
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly TextWriter writer;
    private readonly TimeProvider timeProvider;
    private readonly object writeGate = new();
    private readonly AsyncLocal<Scope?> currentScope = new();

    public RedactedStructuredConsoleLoggerProvider(TextWriter writer, TimeProvider? timeProvider = null)
    {
        this.writer = writer ?? throw new ArgumentNullException(nameof(writer));
        this.timeProvider = timeProvider ?? TimeProvider.System;
    }

    public ILogger CreateLogger(string categoryName) => new RedactedLogger(this, categoryName);

    public void Dispose()
    {
    }

    internal IDisposable BeginScope(object? state)
    {
        var values = ReadValues(state);
        var previous = currentScope.Value;
        currentScope.Value = new Scope(previous, values);
        return new ScopeReset(this, previous);
    }

    internal void Write(
        string category,
        LogLevel level,
        EventId eventId,
        IEnumerable<KeyValuePair<string, object?>>? state,
        string rawMessage,
        Exception? exception)
    {
        var fields = new Dictionary<string, object?>();
        var sensitiveValues = new List<string>();
        if (state is not null)
        {
            foreach (var pair in state)
            {
                if (pair.Key == "{OriginalFormat}")
                {
                    continue;
                }

                if (SensitiveDataRedactor.IsSensitiveKey(pair.Key))
                {
                    var text = Convert.ToString(pair.Value, CultureInfo.InvariantCulture);
                    if (!string.IsNullOrEmpty(text))
                    {
                        sensitiveValues.Add(text);
                    }

                    fields[pair.Key] = SensitiveDataRedactor.Redacted;
                }
                else
                {
                    fields[pair.Key] = SensitiveDataRedactor.RedactValue(pair.Value);
                }
            }
        }

        var scopes = ReadScopeChain();
        var traceId = scopes.TryGetValue(TraceContext.ScopeKey, out var scopedTrace) && scopedTrace is string scopedTraceId
            ? scopedTraceId
            : Activity.Current is { TraceId: var activityTraceId } && activityTraceId != default
                ? activityTraceId.ToHexString()
                : null;

        var entry = new Dictionary<string, object?>
        {
            ["timestamp"] = timeProvider.GetUtcNow().UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
            ["level"] = level.ToString(),
            ["category"] = category,
            ["eventId"] = eventId.Id,
            ["message"] = SensitiveDataRedactor.Redact(rawMessage, sensitiveValues)
        };
        if (traceId is not null)
        {
            entry["traceId"] = traceId;
        }

        if (fields.Count > 0)
        {
            entry["fields"] = fields;
        }

        if (scopes.Count > 0)
        {
            entry["scopes"] = scopes;
        }

        if (exception is not null)
        {
            entry["exception"] = new Dictionary<string, object?>
            {
                ["type"] = exception.GetType().FullName,
                ["stackTrace"] = SensitiveDataRedactor.Redact(exception.StackTrace ?? string.Empty)
            };
        }

        var line = JsonSerializer.Serialize(entry, SerializerOptions);
        lock (writeGate)
        {
            writer.WriteLine(line);
            writer.Flush();
        }
    }

    private Dictionary<string, object?> ReadScopeChain()
    {
        var chain = new List<Scope>();
        for (var scope = currentScope.Value; scope is not null; scope = scope.Parent)
        {
            chain.Add(scope);
        }

        chain.Reverse();
        var merged = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var scope in chain)
        {
            foreach (var pair in scope.Values)
            {
                merged[pair.Key] = pair.Value;
            }
        }

        return merged;
    }

    private static Dictionary<string, object?> ReadValues(object? state)
    {
        var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
        {
            foreach (var pair in pairs)
            {
                values[pair.Key] = SensitiveDataRedactor.IsSensitiveKey(pair.Key)
                    ? SensitiveDataRedactor.Redacted
                    : SensitiveDataRedactor.RedactValue(pair.Value);
            }
        }
        else if (state is not null)
        {
            values["scope"] = SensitiveDataRedactor.RedactValue(state);
        }

        return values;
    }

    private sealed class Scope(Scope? parent, Dictionary<string, object?> values)
    {
        public Scope? Parent { get; } = parent;

        public Dictionary<string, object?> Values { get; } = values;
    }

    private sealed class ScopeReset(RedactedStructuredConsoleLoggerProvider provider, Scope? previous) : IDisposable
    {
        public void Dispose() => provider.currentScope.Value = previous;
    }

    private sealed class RedactedLogger(RedactedStructuredConsoleLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull =>
            provider.BeginScope(state);

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel) || formatter is null)
            {
                return;
            }

            var pairs = state as IEnumerable<KeyValuePair<string, object?>>;
            var message = formatter(state, null);
            provider.Write(category, logLevel, eventId, pairs, message, exception);
        }
    }
}

public static class StructuredLoggingExtensions
{
    public static ILoggingBuilder AddRedactedStructuredLogging(
        this ILoggingBuilder logging, TextWriter? output = null, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(logging);
        logging.ClearProviders();
        logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
        logging.AddProvider(new RedactedStructuredConsoleLoggerProvider(output ?? Console.Out, timeProvider));
        return logging;
    }
}
