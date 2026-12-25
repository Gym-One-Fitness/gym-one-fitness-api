using GymOneFitness.Worker.Outbox;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace GymOneFitness.IntegrationTests.Outbox;

[Collection(nameof(OutboxDatabase))]
public sealed class OutboxRetryTests(OutboxDatabase database) : OutboxTest(database)
{
    [Fact]
    public async Task TransientFailuresFollowBackoffThenDeliver()
    {
        var id = await WriteAsync();
        Handler.AfterWrite = (_, _) => Handler.Calls < 3 ? throw new TimeoutException(Sensitive) : Task.CompletedTask;
        foreach (var delay in new[] { 5.25, 10.25 })
        {
            await PollAsync();
            var row = await ReadAsync(id);
            Assert.Equal(Clock.GetUtcNow().AddSeconds(delay), row.Available);
            Assert.Equal("transient", row.Error);
            Assert.Null(row.Exhausted);
            Assert.Null(row.Delivered);
            Assert.Equal(0, row.Effects + row.Markers);
            Clock.Advance(delay - 0.01);
            await PollAsync();
            Assert.Equal(row, await ReadAsync(id));
            Clock.Advance(0.01);
        }
        await PollAsync();
        Assert.Equal(3, Handler.Calls);
        await AssertDeliveredAsync(id, 3);
    }

    [Fact]
    public async Task ExhaustsAfterMaximumAttempts()
    {
        Options.MaximumAttempts = 2;
        var id = await WriteAsync();
        Handler.AfterWrite = (_, _) => throw new TimeoutException(Sensitive);
        await PollAsync();
        Assert.Equal(0, Exhausted);
        Clock.Advance(5.25);
        await PollAsync();
        var row = await ReadAsync(id);
        Assert.Equal(Clock.GetUtcNow(), row.Exhausted);
        Assert.Null(row.Delivered);
        Assert.Equal("transient", row.Error);
        Assert.Equal(2, row.Attempts);
        Assert.Equal(0, row.Effects + row.Markers);
        Clock.Advance(3600);
        await PollAsync();
        Assert.Equal(row, await ReadAsync(id));
        Assert.Equal(2, Handler.Calls);
        Assert.Equal(0, Delivered);
        Assert.Equal(1, Exhausted);
        AssertLog(id, "Exhausted", 2);
    }
}

[Collection(nameof(OutboxDatabase))]
public sealed class OutboxCrashTests(OutboxDatabase database) : OutboxTest(database)
{
    private sealed class PollClock : ProbeClock
    {
        public TaskCompletionSource<Action> NextPoll { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            NextPoll.TrySetResult(() => callback(state));
            return System.CreateTimer(callback, state, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }
    }

    [Fact]
    public async Task HostedWorkerRecoversFromLostConnectionWithoutRestart()
    {
        var id = await WriteAsync();
        Handler.AfterWrite = async (transaction, ct) =>
        {
            if (Handler.Calls != 1) return;
            var connection = transaction.Connection!;
            await using var terminate = Database.Owner.CreateCommand("SELECT pg_terminate_backend($1, 5000)");
            terminate.Parameters.AddWithValue(connection.ProcessID);
            Assert.Equal(true, await terminate.ExecuteScalarAsync(ct));
            await using var next = new NpgsqlCommand("SELECT 1", connection, transaction);
            await next.ExecuteScalarAsync(ct);
        };
        var clock = new PollClock();
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration["ConnectionStrings:Worker"] = Database.WorkerConnection;
        builder.Services.AddSingleton<TimeProvider>(clock);
        builder.Services.AddSingleton<IOutboxHandler>(Handler);
        builder.Services.AddSingleton(Metrics);
        builder.Services.AddHostedService<OutboxPoller>();
        using var host = builder.Build();
        await host.StartAsync();
        try
        {
            var poller = host.Services.GetServices<IHostedService>().OfType<OutboxPoller>().Single();
            var nextPoll = clock.NextPoll.Task;
            var completed = await Task.WhenAny(nextPoll, poller.ExecuteTask!).WaitAsync(TimeSpan.FromSeconds(10));
            await completed;
            var pending = await ReadAsync(id);
            Assert.Equal(0, pending.Effects + pending.Markers + pending.Attempts);
            Assert.Null(pending.Delivered);
            Assert.Null(pending.Exhausted);
            clock.Advance(31);
            (await nextPoll)();
            await DeliveryCommitted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.False(host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping.IsCancellationRequested);
            Assert.False(poller.ExecuteTask!.IsCompleted);
            var recovered = await ReadAsync(id);
            Assert.Equal(1, recovered.Effects);
            Assert.Equal(1, recovered.Markers);
            Assert.NotNull(recovered.Delivered);
            Assert.Equal(2, Handler.Calls);
        }
        finally
        {
            await host.StopAsync();
        }
    }

    [Fact]
    public async Task RestartAfterUncommittedEffect()
    {
        var id = await WriteAsync();
        using var stop = new CancellationTokenSource();
        Handler.AfterWrite = (_, ct) =>
        {
            stop.Cancel();
            ct.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Dispatcher().PollAsync(stop.Token));
        var rolledBack = await ReadAsync(id);
        Assert.Equal(0, rolledBack.Effects + rolledBack.Markers);
        Assert.Null(rolledBack.Delivered);
        Assert.Null(rolledBack.Exhausted);
        Assert.Equal(0, Delivered + Exhausted);
        Handler.AfterWrite = (_, _) => Task.CompletedTask;
        Clock.Advance(29);
        await PollAsync();
        Assert.Equal(rolledBack, await ReadAsync(id));
        Clock.Advance(1);
        await PollAsync();
        Assert.Equal(2, Handler.Calls);
        await AssertDeliveredAsync(id);
    }
}

[Collection(nameof(OutboxDatabase))]
public sealed class OutboxConcurrencyTests(OutboxDatabase database) : OutboxTest(database)
{
    [Fact]
    public async Task SimultaneousPollsRespectBatchLimit()
    {
        Options.BatchSize = 1;
        var ids = new[] { await WriteAsync(), await WriteAsync(), await WriteAsync() };
        await Task.WhenAll(PollAsync(), PollAsync());
        var rows = await Task.WhenAll(ids.Select(ReadAsync));
        Assert.Single(rows, row => row.Attempts == 0);
        Assert.Equal(2, rows.Sum(row => row.Effects));
        Assert.Equal(2, rows.Sum(row => row.Markers));
        await PollAsync();
        foreach (var id in ids)
        {
            var row = await ReadAsync(id);
            Assert.Equal(1, row.Effects);
            Assert.Equal(1, row.Markers);
            Assert.NotNull(row.Delivered);
        }
    }

    [Fact]
    public async Task TwoWorkersCommitOneEffect()
    {
        var id = await WriteAsync();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Handler.AfterWrite = (_, ct) =>
        {
            entered.TrySetResult();
            return release.Task.WaitAsync(ct);
        };
        var first = PollAsync();
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Clock.Advance(31);
            await PollAsync().WaitAsync(TimeSpan.FromSeconds(10));
            var pending = await ReadAsync(id);
            Assert.Equal(0, pending.Effects + pending.Markers);
            Assert.Null(pending.Delivered);
        }
        finally
        {
            release.TrySetResult();
            await first;
        }
        await AssertDeliveredAsync(id);
        Assert.Equal(1, Handler.Calls);
    }

    [Fact]
    public async Task ReclaimedBatchRejectsPreviousToken()
    {
        var id = await WriteAsync();
        var store = new OutboxStore(Database.Worker);
        var old = Assert.Single(await store.ClaimAsync(Clock.GetUtcNow(), Options, default));
        Clock.Advance(30);
        var current = Assert.Single(await store.ClaimAsync(Clock.GetUtcNow(), Options, default));
        Assert.Equal(Delivery.Stale, await Dispatcher().DeliverAsync(old, default));
        Assert.Equal(0, Handler.Calls);
        Assert.Equal(Delivery.Delivered, await Dispatcher().DeliverAsync(current, default));
        await AssertDeliveredAsync(id);
    }
}
