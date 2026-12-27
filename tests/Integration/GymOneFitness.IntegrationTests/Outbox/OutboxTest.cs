using System.Diagnostics.Metrics;
using System.Text.Json;
using GymOneFitness.Infrastructure;
using GymOneFitness.Infrastructure.Outbox;
using GymOneFitness.Worker.Outbox;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace GymOneFitness.IntegrationTests.Outbox;

internal class ProbeClock : TimeProvider
{
    private DateTimeOffset now = new(2026, 12, 25, 0, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => now;
    public void Advance(double seconds) => now = now.AddSeconds(seconds);
}

internal sealed class ProbeHandler : IOutboxHandler
{
    public const string Type = "foundation.outbox_probe";
    public string EventType => Type;
    public string Consumer => "probe";
    public int Calls { get; private set; }
    public Func<NpgsqlTransaction, CancellationToken, Task> AfterWrite { get; set; } = (_, _) => Task.CompletedTask;

    public bool Accepts(JsonElement payload) => payload.ValueKind == JsonValueKind.Object &&
        payload.EnumerateObject().Count() == 1 && payload.TryGetProperty("probe", out var value) &&
        value.ValueKind == JsonValueKind.String && value.GetString() == "fictional-probe-body";

    public async Task ApplyAsync(Guid id, JsonElement payload, NpgsqlTransaction transaction, CancellationToken ct)
    {
        Calls++;
        await using var command = new NpgsqlCommand("INSERT INTO public.sink VALUES ($1)", transaction.Connection, transaction);
        command.Parameters.AddWithValue(id);
        await command.ExecuteNonQueryAsync(ct);
        await AfterWrite(transaction, ct);
    }
}

internal sealed record Row(int Attempts, DateTimeOffset Available, DateTimeOffset? Delivered,
    DateTimeOffset? Exhausted, string? Error, int Effects, int Markers, Guid? MarkerId, long Version);

public abstract class OutboxTest(OutboxDatabase database) : IAsyncLifetime
{
    private readonly ServiceProvider services = new ServiceCollection().AddMetrics().BuildServiceProvider();
    private readonly MeterListener listener = new();
    private readonly StringWriter output = new();
    private RedactedStructuredConsoleLoggerProvider logs = null!;
    private protected OutboxMetrics Metrics { get; private set; } = null!;
    private protected TaskCompletionSource DeliveryCommitted { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private protected OutboxDatabase Database => database;
    private protected ProbeClock Clock { get; } = new();
    private protected ProbeHandler Handler { get; } = new();
    private protected OutboxOptions Options { get; } = new();
    private protected long Delivered { get; private set; }
    private protected long Exhausted { get; private set; }
    private protected const string Body = """{"probe":"fictional-probe-body"}""";
    private protected const string Sensitive = "fictional-credential-and-health-value";

    public async Task InitializeAsync()
    {
        await database.ExecuteAsync("""
            TRUNCATE public.business_probe, public.sink, infrastructure.outbox_events, infrastructure.processed_events
            """);
        Metrics = new OutboxMetrics(services.GetRequiredService<IMeterFactory>());
        logs = new RedactedStructuredConsoleLoggerProvider(output, Clock);
        listener.InstrumentPublished = (instrument, owner) =>
        {
            if (instrument == Metrics.Delivered || instrument == Metrics.Exhausted)
            {
                owner.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, _, _) =>
        {
            if (instrument.Name == "outbox.delivered")
            {
                Delivered += value;
                DeliveryCommitted.TrySetResult();
            }
            if (instrument.Name == "outbox.exhausted") Exhausted += value;
        });
        listener.Start();
    }

    public async Task DisposeAsync()
    {
        listener.Dispose();
        logs.Dispose();
        await services.DisposeAsync();
        await output.DisposeAsync();
    }

    private protected OutboxDispatcher Dispatcher() =>
        new(database.Worker, [Handler], Options, Clock, () => 0.25, Metrics,
            logs.CreateLogger("Outbox"));

    private protected Task PollAsync() => Dispatcher().PollAsync(default);

    private protected async Task<Guid> WriteAsync(string type = ProbeHandler.Type, string json = Body, bool fail = false)
    {
        await using var connection = await database.Api.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var businessId = Guid.CreateVersion7();
        await using var business = new NpgsqlCommand("INSERT INTO public.business_probe (id) VALUES ($1)", connection, transaction);
        business.Parameters.AddWithValue(businessId);
        await business.ExecuteNonQueryAsync();
        using var payload = JsonDocument.Parse(json);
        var id = await new OutboxWriter(Clock).EnqueueAsync(transaction, type, businessId, payload.RootElement);
        await using var link = new NpgsqlCommand("UPDATE public.business_probe SET event_id = $1 WHERE id = $2", connection, transaction);
        link.Parameters.AddWithValue(id);
        link.Parameters.AddWithValue(businessId);
        await link.ExecuteNonQueryAsync();
        if (fail) throw new InvalidOperationException("Injected before commit");
        await transaction.CommitAsync();
        return id;
    }

    private protected async Task<Row> ReadAsync(Guid id)
    {
        await using var command = database.Owner.CreateCommand("""
            SELECT attempts, available_at, delivered_at, exhausted_at, last_error,
                (SELECT count(*)::int FROM public.sink WHERE event_id = $1),
                (SELECT count(*)::int FROM infrastructure.processed_events WHERE event_id = $1),
                (SELECT id FROM infrastructure.processed_events WHERE event_id = $1 AND consumer = 'probe'),
                version
            FROM infrastructure.outbox_events WHERE id = $1
            """);
        command.Parameters.AddWithValue(id);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return new Row(reader.GetInt32(0), reader.GetFieldValue<DateTimeOffset>(1),
            reader.IsDBNull(2) ? null : reader.GetFieldValue<DateTimeOffset>(2),
            reader.IsDBNull(3) ? null : reader.GetFieldValue<DateTimeOffset>(3),
            reader.IsDBNull(4) ? null : reader.GetString(4), reader.GetInt32(5), reader.GetInt32(6),
            reader.IsDBNull(7) ? null : reader.GetGuid(7), reader.GetInt64(8));
    }

    private protected async Task<Row> AssertDeliveredAsync(Guid id, int attempts = 1)
    {
        var row = await ReadAsync(id);
        Assert.Equal(attempts, row.Attempts);
        Assert.Equal(1, row.Effects);
        Assert.Equal(1, row.Markers);
        Assert.NotNull(row.MarkerId);
        Assert.NotNull(row.Delivered);
        Assert.Null(row.Exhausted);
        Assert.Null(row.Error);
        Assert.Equal(1, Delivered);
        Assert.Equal(0, Exhausted);
        AssertLog(id, "Delivered", attempts);
        return row;
    }

    private protected void AssertLog(Guid id, string outcome, int attempts, string type = ProbeHandler.Type)
    {
        var text = output.ToString();
        Assert.DoesNotContain(Sensitive, text);
        Assert.DoesNotContain("fictional-probe-body", text);
        var entries = text.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => JsonSerializer.Deserialize<JsonElement>(line)).ToList();
        Assert.All(entries, entry =>
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.GetProperty("traceId").GetString()));
            Assert.Equal(id, entry.GetProperty("fields").GetProperty("EventId").GetGuid());
        });
        var terminal = Assert.Single(entries, e => e.GetProperty("fields").GetProperty("Outcome").GetString() == outcome);
        Assert.Equal(outcome == "Exhausted" ? "Error" : "Information", terminal.GetProperty("level").GetString());
        var fields = terminal.GetProperty("fields");
        Assert.Equal(type, fields.GetProperty("EventType").GetString());
        Assert.Equal(attempts, fields.GetProperty("Attempts").GetInt32());
    }
}
