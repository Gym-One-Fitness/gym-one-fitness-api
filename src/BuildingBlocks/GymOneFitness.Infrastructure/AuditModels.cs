using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace GymOneFitness.Infrastructure;

public sealed record AuditWriteRequest(
    string ActorId,
    string Action,
    string TargetType,
    string TargetId,
    string Outcome,
    string? Reason = null,
    string? TraceId = null);

public sealed record AuditRecord(
    long Sequence,
    DateTimeOffset OccurredAt,
    string ActorId,
    string Action,
    string TargetType,
    string TargetId,
    string Outcome,
    string? Reason,
    string? TraceId,
    string PreviousHash,
    string Hash);

public sealed record AuditIntegrityReport(bool IsIntact, IReadOnlyList<long> TamperedSequences);

public interface IAuditReviewerPolicy
{
    bool IsAuthorisedReviewer(System.Security.Claims.ClaimsPrincipal principal);
}

public interface IAuditTamperAlerter
{
    void Alert(IReadOnlyList<long> tamperedSequences);
}

public interface IAuditTrail
{
    ValueTask<AuditRecord> AppendAsync(AuditWriteRequest request, CancellationToken cancellationToken = default);

    ValueTask<IReadOnlyList<AuditRecord>> ReadAsync(
        System.Security.Claims.ClaimsPrincipal principal, CancellationToken cancellationToken = default);

    ValueTask<AuditIntegrityReport> VerifyIntegrityAsync(CancellationToken cancellationToken = default);
}

public static class AuditIntegrity
{
    public const string GenesisHash = "GENESIS";

    public static AuditIntegrityReport Verify(
        IEnumerable<AuditRecord> records, IAuditTamperAlerter? alerter = null)
    {
        ArgumentNullException.ThrowIfNull(records);

        var tampered = new List<long>();
        var expectedSequence = 1L;
        var previousHash = GenesisHash;
        foreach (var record in records)
        {
            var valid = record.Sequence == expectedSequence
                && string.Equals(record.PreviousHash, previousHash, StringComparison.Ordinal)
                && string.Equals(record.Hash, ComputeHash(
                    record.PreviousHash,
                    record.Sequence,
                    record.OccurredAt,
                    record.ActorId,
                    record.Action,
                    record.TargetType,
                    record.TargetId,
                    record.Outcome,
                    record.Reason,
                    record.TraceId), StringComparison.Ordinal);
            if (!valid)
            {
                tampered.Add(record.Sequence);
            }

            expectedSequence = record.Sequence + 1;
            previousHash = record.Hash;
        }

        if (tampered.Count > 0)
        {
            alerter?.Alert(tampered);
        }

        return new AuditIntegrityReport(tampered.Count == 0, tampered);
    }

    internal static string ComputeHash(
        string previousHash,
        long sequence,
        DateTimeOffset occurredAt,
        string actorId,
        string action,
        string targetType,
        string targetId,
        string outcome,
        string? reason,
        string? traceId)
    {
        var payload = string.Join('\n',
            previousHash,
            sequence.ToString(CultureInfo.InvariantCulture),
            occurredAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            actorId,
            action,
            targetType,
            targetId,
            outcome,
            reason ?? string.Empty,
            traceId ?? string.Empty);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();
    }
}
