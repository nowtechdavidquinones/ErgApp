using ErgApp.Application.Ergs;

namespace ErgApp.Application.Workouts;

public sealed record WorkoutObservers(
    IProgress<WorkoutProgress>? Progress = null,
    IProgress<ErgConnectionChange>? ConnectionChanges = null,
    IProgress<ErgLiveSample>? LiveSamples = null,
    IProgress<ErgReadinessChange>? Readiness = null,
    ManualSteps? Manual = null)
{
    public static WorkoutObservers None { get; } = new();
}
