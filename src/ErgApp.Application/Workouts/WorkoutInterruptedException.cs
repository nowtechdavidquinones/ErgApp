using ErgApp.Application.Ergs;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Workouts;

public sealed class WorkoutInterruptedException : Exception
{
    public WorkoutInterruptedException(WorkoutPlan plan, CompletedWorkout? incompleteWorkout, ErgConnectionLostException connectionLost)
        : base(BuildMessage(plan, incompleteWorkout?.Results ?? []), connectionLost)
    {
        ArgumentNullException.ThrowIfNull(connectionLost);
        Plan = plan;
        IncompleteWorkout = incompleteWorkout;
        ConnectionLost = connectionLost;
    }

    public WorkoutPlan Plan { get; }

    public CompletedWorkout? IncompleteWorkout { get; }

    public IReadOnlyList<SegmentResult> CompletedResults => IncompleteWorkout?.Results ?? [];

    public ErgConnectionLostException ConnectionLost { get; }

    private static string BuildMessage(WorkoutPlan plan, IReadOnlyList<SegmentResult> completedResults)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(completedResults);
        return $"The workout '{plan.Name}' was interrupted after {completedResults.Count} of {plan.Segments.Count} segments.";
    }
}
