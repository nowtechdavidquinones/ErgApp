using ErgApp.Application.Ergs;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Workouts;

public sealed class WorkoutInterruptedException : Exception
{
    public WorkoutInterruptedException(WorkoutPlan plan, IReadOnlyList<SegmentResult> completedResults, ErgConnectionLostException connectionLost)
        : base(BuildMessage(plan, completedResults), connectionLost)
    {
        ArgumentNullException.ThrowIfNull(connectionLost);
        Plan = plan;
        CompletedResults = completedResults;
        ConnectionLost = connectionLost;
    }

    public WorkoutPlan Plan { get; }

    public IReadOnlyList<SegmentResult> CompletedResults { get; }

    public ErgConnectionLostException ConnectionLost { get; }

    private static string BuildMessage(WorkoutPlan plan, IReadOnlyList<SegmentResult> completedResults)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(completedResults);
        return $"The workout '{plan.Name}' was interrupted after {completedResults.Count} of {plan.Segments.Count} segments.";
    }
}
