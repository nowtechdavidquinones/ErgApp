namespace ErgApp.Domain.Workouts;

/// <summary>Intervals: what counts is the work done in each segment, not the clock, so the rests and transitions stay out of the time.</summary>
public sealed record IntervalsScoring : WorkoutScoring
{
    public override TransitionTiming TransitionTiming => TransitionTiming.Excluded;

    public override TimeSpan? TimeCap => null;
}
