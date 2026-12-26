using Npgsql;

namespace GymOneFitness.IntegrationTests.Outbox;

[Collection(nameof(OutboxDatabase))]
public sealed class OutboxSecurityTests(OutboxDatabase database) : OutboxTest(database)
{
    [Fact]
    public async Task WorkerRoleCanDeliverButCannotAccessUnrelatedRecords()
    {
        var id = await WriteAsync();
        await PollAsync();
        var original = await AssertDeliveredAsync(id);
        await using var lookup = Database.Worker.CreateCommand("""
            SELECT event_id FROM infrastructure.processed_events WHERE consumer = 'probe'
            """);
        Assert.Equal(id, await lookup.ExecuteScalarAsync());
        foreach (var sql in new[]
        {
            "UPDATE infrastructure.processed_events SET consumer = 'other'",
            "DELETE FROM infrastructure.processed_events",
            "UPDATE infrastructure.outbox_events SET payload = '{}'::jsonb",
            "DELETE FROM infrastructure.outbox_events",
            "SELECT * FROM users.users",
            "SELECT * FROM public.business_probe"
        })
        {
            await using var command = Database.Worker.CreateCommand(sql);
            var denied = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, denied.SqlState);
        }
        await using var identity = new NpgsqlConnection(Database.IdentityConnection);
        var error = await Assert.ThrowsAsync<PostgresException>(() => identity.OpenAsync());
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
        Assert.Equal(original, await AssertDeliveredAsync(id));
    }

    [Fact]
    public async Task DirectlyInsertedUnknownEventReachesNoDestination()
    {
        var id = Guid.CreateVersion7();
        await using var command = Database.Owner.CreateCommand("""
            INSERT INTO infrastructure.outbox_events
                (id, event_type, aggregate_id, payload, available_at, created_at, updated_at)
            VALUES ($1, $2, $1, $3::jsonb, $4, $4, $4)
            """);
        command.Parameters.AddWithValue(id);
        command.Parameters.AddWithValue($"https://fictional.invalid/{Sensitive}");
        command.Parameters.AddWithValue(Body);
        command.Parameters.AddWithValue(Clock.GetUtcNow());
        await command.ExecuteNonQueryAsync();
        await PollAsync();
        var row = await ReadAsync(id);
        Assert.Equal("unregistered", row.Error);
        Assert.NotNull(row.Exhausted);
        Assert.Null(row.Delivered);
        Assert.Equal(0, Handler.Calls);
        Assert.Equal(0, row.Markers + row.Effects);
        AssertLog(id, "Exhausted", 1, "unregistered");
    }
}
