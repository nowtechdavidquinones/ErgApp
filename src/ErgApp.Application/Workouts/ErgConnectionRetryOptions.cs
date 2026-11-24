namespace ErgApp.Application.Workouts;

public sealed record ErgConnectionRetryOptions
{
    public static readonly ErgConnectionRetryOptions Default = new(maxAttempts: 3, delayBetweenAttempts: TimeSpan.FromSeconds(2));

    public ErgConnectionRetryOptions(int maxAttempts, TimeSpan delayBetweenAttempts)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxAttempts);
        ArgumentOutOfRangeException.ThrowIfLessThan(delayBetweenAttempts, TimeSpan.Zero);
        MaxAttempts = maxAttempts;
        DelayBetweenAttempts = delayBetweenAttempts;
    }

    public int MaxAttempts { get; }

    public TimeSpan DelayBetweenAttempts { get; }
}
