using Npgsql;

namespace GymOneFitness.Worker.Outbox;

internal readonly record struct Claim(Guid Id, string Token);
internal sealed record PendingEvent(string Type, string Json, int Attempts, string? Token);

internal sealed class OutboxStore(NpgsqlDataSource source)
{
    public async Task<List<Claim>> ClaimAsync(DateTimeOffset now, OutboxOptions options, CancellationToken ct)
    {
        await using var command = source.CreateCommand("""
            WITH due AS (
                SELECT id FROM infrastructure.outbox_events
                WHERE delivered_at IS NULL AND exhausted_at IS NULL AND available_at <= $1
                  AND (locked_until IS NULL OR locked_until <= $1)
                ORDER BY available_at, id LIMIT $2 FOR UPDATE SKIP LOCKED
            )
            UPDATE infrastructure.outbox_events AS e
            SET locked_by = $3, locked_until = $4, updated_at = $1, version = version + 1
            FROM due WHERE e.id = due.id RETURNING e.id
            """);
        var token = Guid.NewGuid().ToString("N");
        command.Parameters.AddWithValue(now);
        command.Parameters.AddWithValue(options.BatchSize);
        command.Parameters.AddWithValue(token);
        command.Parameters.AddWithValue(options.LeaseUntil(now));
        var batch = new List<Claim>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            batch.Add(new Claim(reader.GetGuid(0), token));
        }
        return batch;
    }

    public static async Task<PendingEvent> LockAsync(NpgsqlTransaction transaction, Guid id, CancellationToken ct)
    {
        // Keep the lock until commit, including across a handler rollback to its savepoint.
        await using var command = new NpgsqlCommand("""
            SELECT event_type, payload::text, attempts, locked_by
            FROM infrastructure.outbox_events WHERE id = $1 FOR UPDATE
            """, transaction.Connection, transaction);
        command.Parameters.AddWithValue(id);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            throw new InvalidOperationException("Claimed outbox event is missing.");
        }
        return new PendingEvent(reader.GetString(0), reader.GetString(1), reader.GetInt32(2),
            reader.IsDBNull(3) ? null : reader.GetString(3));
    }

    public static async Task<bool> WasProcessedAsync(NpgsqlTransaction transaction, string consumer,
        Guid id, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("""
            SELECT 1 FROM infrastructure.processed_events WHERE consumer = $1 AND event_id = $2
            """, transaction.Connection, transaction);
        command.Parameters.AddWithValue(consumer);
        command.Parameters.AddWithValue(id);
        return await command.ExecuteScalarAsync(ct) is not null;
    }

    public static async Task MarkAsync(NpgsqlTransaction transaction, string consumer, Guid id, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO infrastructure.processed_events (consumer, event_id) VALUES ($1, $2)
            """, transaction.Connection, transaction);
        command.Parameters.AddWithValue(consumer);
        command.Parameters.AddWithValue(id);
        await command.ExecuteNonQueryAsync(ct);
    }

    public static async Task CompleteAsync(NpgsqlTransaction transaction, Guid id, DateTimeOffset now,
        string? error, DateTimeOffset? retryAt, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("""
            UPDATE infrastructure.outbox_events SET
                delivered_at = CASE WHEN $3::text IS NULL THEN $2 END,
                exhausted_at = CASE WHEN $3 IS NOT NULL AND $4::timestamptz IS NULL THEN $2 END,
                available_at = COALESCE($4, available_at), attempts = attempts + 1,
                locked_by = NULL, locked_until = NULL, last_error = $3, updated_at = $2, version = version + 1
            WHERE id = $1
            """, transaction.Connection, transaction);
        command.Parameters.AddWithValue(id);
        command.Parameters.AddWithValue(now);
        command.Parameters.AddWithValue((object?)error ?? DBNull.Value);
        command.Parameters.AddWithValue((object?)retryAt ?? DBNull.Value);
        await command.ExecuteNonQueryAsync(ct);
    }
}
