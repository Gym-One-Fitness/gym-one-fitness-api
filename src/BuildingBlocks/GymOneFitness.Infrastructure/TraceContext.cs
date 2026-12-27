using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace GymOneFitness.Infrastructure;

public static class TraceContext
{
    public const string ItemKey = "GymOneFitness.TraceId";
    public const string ScopeKey = "TraceId";

    public static string GetTraceId(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Items[ItemKey] is string existing && !string.IsNullOrWhiteSpace(existing))
        {
            return existing;
        }

        var traceId = Activity.Current is { TraceId: var activityTraceId } && activityTraceId != default
            ? activityTraceId.ToHexString()
            : !string.IsNullOrWhiteSpace(context.TraceIdentifier)
                ? context.TraceIdentifier
                : Guid.NewGuid().ToString("N");
        context.Items[ItemKey] = traceId;
        return traceId;
    }

    public static IDisposable BeginBackgroundOperation(
        ILogger logger, string operation, out string traceId, string? correlationId = null)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        traceId = string.IsNullOrWhiteSpace(correlationId) ? Guid.NewGuid().ToString("N") : correlationId;
        return logger.BeginScope(new Dictionary<string, object?>
        {
            [ScopeKey] = traceId,
            ["Operation"] = operation
        }) ?? NoopDisposable.Instance;
    }

    private sealed class NoopDisposable : IDisposable
    {
        public static readonly NoopDisposable Instance = new();

        public void Dispose()
        {
        }
    }
}
