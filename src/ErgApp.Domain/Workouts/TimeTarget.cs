namespace ErgApp.Domain.Workouts;

public sealed record TimeTarget : SegmentTarget
{
    public TimeTarget(TimeSpan duration)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(duration, TimeSpan.Zero);
        Duration = duration;
    }

    public TimeSpan Duration { get; }
}
