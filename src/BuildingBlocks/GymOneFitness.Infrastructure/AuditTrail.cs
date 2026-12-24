using System.Diagnostics;
using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace GymOneFitness.Infrastructure;

internal sealed class AppendOnlyAuditTrail(
    TimeProvider timeProvider,
    IAuditReviewerPolicy reviewerPolicy,
    IAuditTamperAlerter tamperAlerter,
    ILogger<AppendOnlyAuditTrail> logger) : IAuditTrail
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly List<AuditRecord> records = [];

    public async ValueTask<AuditRecord> AppendAsync(
        AuditWriteRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ActorId);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Action);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.TargetType);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.TargetId);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Outcome);

        await gate.WaitAsync(cancellationToken);
        try
        {
            var occurredAt = timeProvider.GetUtcNow();
            var sequence = records.Count + 1L;
            var previousHash = records.Count == 0 ? AuditIntegrity.GenesisHash : records[^1].Hash;
            var traceId = string.IsNullOrWhiteSpace(request.TraceId)
                ? Activity.Current is { TraceId: var activityTraceId } && activityTraceId != default
                    ? activityTraceId.ToHexString()
                    : null
                : request.TraceId;
            var reason = string.IsNullOrWhiteSpace(request.Reason)
                ? null
                : SensitiveDataRedactor.Redact(request.Reason);
            var hash = AuditIntegrity.ComputeHash(
                previousHash, sequence, occurredAt, request.ActorId, request.Action,
                request.TargetType, request.TargetId, request.Outcome, reason, traceId);
            var record = new AuditRecord(
                sequence, occurredAt, request.ActorId, request.Action, request.TargetType,
                request.TargetId, request.Outcome, reason, traceId, previousHash, hash);
            records.Add(record);

            // Record only minimal references; reason and contents are not written to operational logs.
            logger.LogInformation(
                "Audit event {Action} {Outcome} by {ActorId} for {TargetType} {TargetId} {TraceId}",
                record.Action, record.Outcome, record.ActorId, record.TargetType, record.TargetId, record.TraceId);
            return record;
        }
        finally
        {
            gate.Release();
        }
    }

    public async ValueTask<IReadOnlyList<AuditRecord>> ReadAsync(
        ClaimsPrincipal principal, CancellationToken cancellationToken = default)
    {
        if (principal is null || !reviewerPolicy.IsAuthorisedReviewer(principal))
        {
            logger.LogWarning("Audit history read denied");
            throw new UnauthorizedAccessException("Audit history access is restricted to authorised reviewers.");
        }

        var actor = principal.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? principal.Identity?.Name
            ?? "unknown";
        logger.LogInformation(
            "Audit history read by {ActorId} for trace {TraceId}",
            actor, Activity.Current?.TraceId.ToString() ?? "none");

        await gate.WaitAsync(cancellationToken);
        try
        {
            return records.ToArray();
        }
        finally
        {
            gate.Release();
        }
    }

    public async ValueTask<AuditIntegrityReport> VerifyIntegrityAsync(CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            return AuditIntegrity.Verify(records.ToArray(), tamperAlerter);
        }
        finally
        {
            gate.Release();
        }
    }
}

public sealed class AuditReviewerPolicy : IAuditReviewerPolicy
{
    public bool IsAuthorisedReviewer(ClaimsPrincipal principal)
    {
        ArgumentNullException.ThrowIfNull(principal);
        return principal.Identity?.IsAuthenticated == true
            && principal.IsInRole("Administrator")
            && principal.FindAll("permission").Any(
                claim => string.Equals(claim.Value, "audit.read", StringComparison.Ordinal));
    }
}

public sealed class LoggingAuditTamperAlerter(ILogger<LoggingAuditTamperAlerter> logger) : IAuditTamperAlerter
{
    public void Alert(IReadOnlyList<long> tamperedSequences)
    {
        ArgumentNullException.ThrowIfNull(tamperedSequences);
        logger.LogCritical(
            "Audit tamper detected at sequences {Sequences}",
            string.Join(',', tamperedSequences));
    }
}

public static class AuditTrailExtensions
{
    public static IServiceCollection AddFoundationAuditTrail(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IAuditReviewerPolicy, AuditReviewerPolicy>();
        services.TryAddSingleton<IAuditTamperAlerter, LoggingAuditTamperAlerter>();
        services.TryAddSingleton<IAuditTrail, AppendOnlyAuditTrail>();
        return services;
    }
}
