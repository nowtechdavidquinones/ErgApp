namespace ErgApp.Domain.Workouts;

public abstract record WorkoutScoring
{
    public abstract TransitionTiming TransitionTiming { get; }

    public abstract TimeSpan? TimeCap { get; }

    protected static void EnsureValidTimeCap(TimeSpan? timeCap, string parameterName)
    {
        if (timeCap is TimeSpan cap && cap <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(parameterName, cap, "A time cap must be longer than zero.");
        }
    }
}
