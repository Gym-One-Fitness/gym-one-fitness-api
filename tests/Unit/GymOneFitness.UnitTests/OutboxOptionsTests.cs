using GymOneFitness.Worker.Outbox;

namespace GymOneFitness.UnitTests;

public sealed class OutboxOptionsTests
{
    [Fact]
    public void DefaultLeaseAndExponentialDelayUseSuppliedTimeAndJitter()
    {
        var now = DateTimeOffset.UnixEpoch;
        var options = new OutboxOptions();
        Assert.True(options.IsValid());
        Assert.Equal(20, options.BatchSize);
        Assert.Equal(TimeSpan.FromSeconds(1), options.PollInterval);
        Assert.Equal(now.AddSeconds(30), options.LeaseUntil(now));
        Assert.Equal(5, options.MaximumAttempts);
        Assert.Equal(now.AddSeconds(5.25), options.RetryAt(now, 1, 0.25));
        Assert.Equal(now.AddSeconds(40.75), options.RetryAt(now, 4, 0.75));
    }

    [Fact]
    public void RejectsUnboundedOrEmptyLimits()
    {
        Assert.False(new OutboxOptions { BatchSize = 0 }.IsValid());
        Assert.False(new OutboxOptions { MaximumAttempts = int.MaxValue }.IsValid());
        Assert.False(new OutboxOptions { Lease = TimeSpan.Zero }.IsValid());
        Assert.False(new OutboxOptions { PollInterval = TimeSpan.Zero }.IsValid());
        Assert.False(new OutboxOptions { InitialBackoff = TimeSpan.MinValue }.IsValid());
    }
}
