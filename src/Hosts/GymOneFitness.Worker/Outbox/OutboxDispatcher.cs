using System.Data;
using System.Text.Json;
using GymOneFitness.Infrastructure;
using Npgsql;

namespace GymOneFitness.Worker.Outbox;

internal interface IOutboxHandler
{
    string EventType { get; }
    string Consumer { get; }
    bool Accepts(JsonElement payload);
    Task ApplyAsync(Guid id, JsonElement payload, NpgsqlTransaction transaction, CancellationToken ct);
}

internal enum Delivery { Stale, AlreadyProcessed, Delivered, Retrying, Exhausted }

internal sealed class OutboxDispatcher(NpgsqlDataSource source, IEnumerable<IOutboxHandler> handlers,
    OutboxOptions options, TimeProvider clock, Func<double> jitter, OutboxMetrics metrics, ILogger logger)
{
    private readonly Dictionary<string, IOutboxHandler> registry =
        handlers.ToDictionary(handler => handler.EventType, StringComparer.Ordinal);
    private readonly OutboxStore store = new(source);

    public async Task PollAsync(CancellationToken ct)
    {
        foreach (var claim in await store.ClaimAsync(clock.GetUtcNow(), options, ct))
        {
            await DeliverAsync(claim, ct);
        }
    }

    internal async Task<Delivery> DeliverAsync(Claim claim, CancellationToken ct)
    {
        using var scope = TraceContext.BeginBackgroundOperation(logger, "Outbox.Deliver", out _);
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var item = await OutboxStore.LockAsync(transaction, claim.Id, ct);
        registry.TryGetValue(item.Type, out var handler);
        if (handler is not null && await OutboxStore.WasProcessedAsync(transaction, handler.Consumer, claim.Id, ct))
        {
            return Delivery.AlreadyProcessed;
        }

        // A newer claim may have replaced the lease while this item waited in a batch.
        if (item.Token != claim.Token || item.Token is null)
        {
            return Delivery.Stale;
        }

        var attempt = item.Attempts + 1;
        var error = handler is null ? "unregistered" : await ApplyAsync(handler, claim.Id, item.Json, transaction, ct);
        var now = clock.GetUtcNow();
        DateTimeOffset? retryAt = error == "transient" && attempt < options.MaximumAttempts
            ? options.RetryAt(now, attempt, jitter()) : null;
        if (error is null)
        {
            await OutboxStore.MarkAsync(transaction, handler!.Consumer, claim.Id, ct);
        }
        await OutboxStore.CompleteAsync(transaction, claim.Id, now, error, retryAt, ct);
        await transaction.CommitAsync(ct);

        var outcome = error is null ? Delivery.Delivered : retryAt is null ? Delivery.Exhausted : Delivery.Retrying;
        if (outcome == Delivery.Delivered)
        {
            metrics.Delivered.Add(1);
        }
        else if (outcome == Delivery.Exhausted)
        {
            metrics.Exhausted.Add(1);
        }
        // Unknown types come from untrusted rows and may themselves contain sensitive text.
        logger.Log(outcome == Delivery.Exhausted ? LogLevel.Error : LogLevel.Information,
            "Outbox {EventId} {EventType} attempt {Attempts}: {Outcome} ({Classification})",
            claim.Id, handler?.EventType ?? "unregistered", attempt, outcome, error ?? "success");
        return outcome;
    }

    private static async Task<string?> ApplyAsync(IOutboxHandler handler, Guid id, string json,
        NpgsqlTransaction transaction, CancellationToken ct)
    {
        var connection = transaction.Connection!;
        await transaction.SaveAsync("effect", ct);
        try
        {
            using var document = JsonDocument.Parse(json);
            if (!handler.Accepts(document.RootElement))
            {
                return "invalid_payload";
            }
            await handler.ApplyAsync(id, document.RootElement, transaction, ct);
            return null;
        }
        // A broken connection invalidates the transaction and its savepoints. Let the
        // poller handle the original store failure and recover the lease after expiry.
        catch (Exception error) when (!ct.IsCancellationRequested && connection.State == ConnectionState.Open)
        {
            await transaction.RollbackAsync("effect", ct);
            return error switch
            {
                TimeoutException or NpgsqlException { IsTransient: true } => "transient",
                JsonException => "invalid_payload",
                _ => "permanent"
            };
        }
    }
}
