using ErgApp.Domain.Results;

namespace ErgApp.Application.SavedWorkouts;

/// <summary>A saved workout with the last time it was done on the machines, if ever.</summary>
public sealed record SavedWorkoutEntry(SavedWorkout Workout, CompletedWorkout? LastDone)
{
    /// <summary>When it was last saved or done, whichever came later.</summary>
    public DateTimeOffset LastTouchedAt => LastDone is { } done && done.StartedAt > Workout.SavedAt ? done.StartedAt : Workout.SavedAt;
}
