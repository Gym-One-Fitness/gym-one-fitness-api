using GymOneFitness.Worker.Outbox;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GymOneFitness.IntegrationTests.Outbox;

[Collection(nameof(OutboxDatabase))]
public sealed class OutboxAtomicityTests(OutboxDatabase database) : OutboxTest(database)
{
    [Fact]
    public async Task CommitPersistsBusinessRowAndEvent()
    {
        var id = await WriteAsync();
        Assert.Equal(7, id.Version);
        await using var command = Database.Owner.CreateCommand("""
            SELECT b.event_id, e.id, e.available_at, e.attempts, e.locked_by, e.delivered_at, e.exhausted_at
            FROM public.business_probe b FULL JOIN infrastructure.outbox_events e ON b.id = e.aggregate_id
            """);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(id, reader.GetGuid(0));
        Assert.Equal(id, reader.GetGuid(1));
        Assert.Equal(Clock.GetUtcNow(), reader.GetFieldValue<DateTimeOffset>(2));
        Assert.Equal(0, reader.GetInt32(3));
        Assert.True(reader.IsDBNull(4) && reader.IsDBNull(5) && reader.IsDBNull(6));
        Assert.False(await reader.ReadAsync());
    }

    [Fact]
    public async Task RollbackPersistsNeitherRow()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => WriteAsync(fail: true));
        Assert.Equal("Injected before commit", error.Message);
        await using var command = Database.Owner.CreateCommand("""
            SELECT (SELECT count(*) FROM public.business_probe) + (SELECT count(*) FROM infrastructure.outbox_events)
            """);
        Assert.Equal(0L, await command.ExecuteScalarAsync());
    }
}

[Collection(nameof(OutboxDatabase))]
public sealed class OutboxDeliveryTests(OutboxDatabase database) : OutboxTest(database)
{
    [Fact]
    public async Task HostedWorkerPollsWithItsOwnConnectionAndRegisteredHandler()
    {
        var id = await WriteAsync();
        await using var host = new WebApplicationFactory<Worker.Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Gym:TimeZone"] = "Europe/London",
                    ["ConnectionStrings:Worker"] = Database.WorkerConnection
                }));
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<TimeProvider>(Clock);
                services.AddSingleton<IOutboxHandler>(Handler);
                services.AddSingleton(Metrics);
            });
        });
        using var client = host.CreateClient();
        await DeliveryCommitted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var row = await ReadAsync(id);
        Assert.Equal(1, row.Effects);
        Assert.Equal(1, row.Markers);
        Assert.NotNull(row.Delivered);
    }

    [Fact]
    public async Task DeliversPendingEventOnce()
    {
        var id = await WriteAsync();
        await PollAsync();
        await PollAsync();
        await AssertDeliveredAsync(id);
        Assert.Equal(1, Handler.Calls);
    }

    [Theory]
    [InlineData("unknown", Body, "unregistered")]
    [InlineData(ProbeHandler.Type, """{"health":"fictional-credential-and-health-value"}""", "invalid_payload")]
    public async Task RejectsUnknownTypeOrInvalidPayload(string type, string body, string classification)
    {
        var id = await WriteAsync(type, body);
        await PollAsync();
        Clock.Advance(3600);
        await PollAsync();
        var row = await ReadAsync(id);
        Assert.NotNull(row.Exhausted);
        Assert.Null(row.Delivered);
        Assert.Equal(classification, row.Error);
        Assert.Equal(1, row.Attempts);
        Assert.Equal(0, Handler.Calls);
        Assert.Equal(0, row.Effects + row.Markers);
        Assert.Equal(1, Exhausted);
        AssertLog(id, "Exhausted", 1, type == "unknown" ? "unregistered" : type);
    }

    [Fact]
    public async Task ReplayDoesNotRepeatEffect()
    {
        var id = await WriteAsync();
        var claim = Assert.Single(await new OutboxStore(Database.Worker).ClaimAsync(Clock.GetUtcNow(), Options, default));
        Assert.Equal(Delivery.Delivered, await Dispatcher().DeliverAsync(claim, default));
        var original = await AssertDeliveredAsync(id);
        Clock.Advance(90);
        Assert.Equal(Delivery.AlreadyProcessed, await Dispatcher().DeliverAsync(claim, default));
        Assert.Equal(original, await AssertDeliveredAsync(id));
        Assert.Equal(1, Handler.Calls);
    }
}
