using System.Diagnostics.Metrics;
using GymOneFitness.Infrastructure;
using Microsoft.Extensions.Options;
using Npgsql;

namespace GymOneFitness.Worker.Outbox;

internal sealed class OutboxMetrics
{
    public OutboxMetrics(IMeterFactory factory)
    {
        var meter = factory.Create("GymOneFitness.Outbox");
        Delivered = meter.CreateCounter<long>("outbox.delivered");
        Exhausted = meter.CreateCounter<long>("outbox.exhausted");
    }

    public Counter<long> Delivered { get; }
    public Counter<long> Exhausted { get; }
}

internal sealed class OutboxPoller(
    IConfiguration configuration, IOptions<OutboxOptions> options, TimeProvider clock,
    IEnumerable<IOutboxHandler> handlers, OutboxMetrics metrics, ILogger<OutboxPoller> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (configuration.GetConnectionString("Worker") is not { } connectionString)
        {
            return; // Liveness stays available during provisioning.
        }

        await using var source = NpgsqlDataSource.Create(connectionString);
        var dispatcher = new OutboxDispatcher(source, handlers, options.Value, clock,
            Random.Shared.NextDouble, metrics, logger);
        var provisioned = false;
        var unavailable = false;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                provisioned = provisioned || await IsProvisionedAsync(source, stoppingToken);
                if (provisioned)
                {
                    await dispatcher.PollAsync(stoppingToken);
                    unavailable = false;
                }
                else if (!unavailable)
                {
                    logger.LogWarning("Outbox waiting for migration and runtime grants.");
                    unavailable = true;
                }
            }
            catch (Exception error) when (error is NpgsqlException or TimeoutException)
            {
                provisioned = false;
                if (!unavailable)
                {
                    using var scope = TraceContext.BeginBackgroundOperation(logger, "Outbox.Poll", out _);
                    logger.LogError("Outbox store unavailable. Check connectivity, migration and grants.");
                    unavailable = true;
                }
            }

            await Task.Delay(options.Value.PollInterval, clock, stoppingToken);
        }
    }

    private static async Task<bool> IsProvisionedAsync(NpgsqlDataSource source, CancellationToken ct)
    {
        // The catalogue exposes only tables visible to this role. A fresh Compose volume has neither.
        await using var command = source.CreateCommand("""
            SELECT count(*) = 2 FROM information_schema.tables
            WHERE table_schema = 'infrastructure' AND table_name IN ('outbox_events', 'processed_events')
            """);
        return await command.ExecuteScalarAsync(ct) is true;
    }
}
