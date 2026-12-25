using System.Text.Json;
using Npgsql;
using NpgsqlTypes;

namespace GymOneFitness.Infrastructure.Outbox;

public sealed class OutboxWriter(TimeProvider clock)
{
    // The caller owns the business transaction, including commit or rollback.
    public async Task<Guid> EnqueueAsync(NpgsqlTransaction transaction, string eventType,
        Guid aggregateId, JsonElement payload, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventType);
        if (payload.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException("An outbox event requires a JSON object.", nameof(payload));
        }

        var connection = transaction.Connection ?? throw new InvalidOperationException("A live transaction is required.");
        var now = clock.GetUtcNow();
        var id = Guid.CreateVersion7(now);
        await using var command = new NpgsqlCommand("""
            INSERT INTO infrastructure.outbox_events
                (id, event_type, aggregate_id, payload, available_at, created_at, updated_at)
            VALUES ($1, $2, $3, $4, $5, $5, $5)
            """, connection, transaction);
        command.Parameters.AddWithValue(id);
        command.Parameters.AddWithValue(eventType);
        command.Parameters.AddWithValue(aggregateId);
        command.Parameters.AddWithValue(NpgsqlDbType.Jsonb, payload.GetRawText());
        command.Parameters.AddWithValue(now);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return id;
    }
}
