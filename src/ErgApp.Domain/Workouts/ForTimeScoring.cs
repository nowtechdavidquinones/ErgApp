namespace ErgApp.Domain.Workouts;

public sealed record ForTimeScoring : WorkoutScoring
{
    public ForTimeScoring(TransitionTiming transitionTiming, TimeSpan? timeCap = null)
    {
        if (!Enum.IsDefined(transitionTiming))
        {
            throw new ArgumentOutOfRangeException(nameof(transitionTiming), transitionTiming, "Unknown transition timing.");
        }

        EnsureValidTimeCap(timeCap, nameof(timeCap));
        TransitionTiming = transitionTiming;
        TimeCap = timeCap;
    }

    public override TransitionTiming TransitionTiming { get; }

    public override TimeSpan? TimeCap { get; }
}
