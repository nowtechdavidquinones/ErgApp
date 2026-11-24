namespace ErgApp.Infrastructure.Bluetooth;

public sealed record Pm5ReconnectionOptions
{
    public static readonly Pm5ReconnectionOptions Default = new(
        maxAttempts: 3,
        attemptTimeout: TimeSpan.FromSeconds(10),
        delayBetweenAttempts: TimeSpan.FromSeconds(2));

    public Pm5ReconnectionOptions(int maxAttempts, TimeSpan attemptTimeout, TimeSpan delayBetweenAttempts)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxAttempts);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(attemptTimeout, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(delayBetweenAttempts, TimeSpan.Zero);
        MaxAttempts = maxAttempts;
        AttemptTimeout = attemptTimeout;
        DelayBetweenAttempts = delayBetweenAttempts;
    }

    public int MaxAttempts { get; }

    public TimeSpan AttemptTimeout { get; }

    public TimeSpan DelayBetweenAttempts { get; }
}
