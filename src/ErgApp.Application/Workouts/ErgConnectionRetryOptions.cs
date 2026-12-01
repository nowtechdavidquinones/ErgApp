namespace ErgApp.Application.Workouts;

public sealed record ErgConnectionRetryOptions
{
    /// <summary>About half a minute in all: time to walk to a monitor that fell asleep and press a button.</summary>
    public static readonly ErgConnectionRetryOptions Default = new(maxAttempts: 6, delayBetweenAttempts: TimeSpan.FromSeconds(3));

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
