namespace ErgApp.Domain.Workouts;

public sealed record AmrapScoring : WorkoutScoring
{
    public AmrapScoring(TimeSpan timeCap)
    {
        EnsureValidTimeCap(timeCap, nameof(timeCap));
        Duration = timeCap;
    }

    public TimeSpan Duration { get; }

    public override TransitionTiming TransitionTiming => TransitionTiming.Included;

    public override TimeSpan? TimeCap => Duration;
}
