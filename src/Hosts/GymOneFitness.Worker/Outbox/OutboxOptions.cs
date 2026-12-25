namespace GymOneFitness.Worker.Outbox;

internal sealed class OutboxOptions
{
    public int BatchSize { get; set; } = 20;
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(1);
    public TimeSpan Lease { get; set; } = TimeSpan.FromSeconds(30);
    public int MaximumAttempts { get; set; } = 5;
    public TimeSpan InitialBackoff { get; set; } = TimeSpan.FromSeconds(5);

    public bool IsValid() =>
        BatchSize is >= 1 and <= 1000 && MaximumAttempts is >= 1 and <= 20 &&
        ValidInterval(PollInterval) && ValidInterval(Lease) && ValidInterval(InitialBackoff);

    private static bool ValidInterval(TimeSpan interval) =>
        interval >= TimeSpan.FromMilliseconds(1) && interval <= TimeSpan.FromHours(1);

    public DateTimeOffset LeaseUntil(DateTimeOffset now) => now + Lease;

    public DateTimeOffset RetryAt(DateTimeOffset now, int attempt, double jitter) =>
        now + InitialBackoff * Math.Pow(2, attempt - 1) + TimeSpan.FromSeconds(jitter);
}
