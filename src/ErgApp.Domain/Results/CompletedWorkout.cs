using System.Collections.Immutable;

using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.Domain.Results;

public sealed class CompletedWorkout
{
    public CompletedWorkout(CompletedWorkoutId id, WorkoutPlan plan, IEnumerable<SegmentResult> results)
    {
        if (id == default)
        {
            throw new ArgumentException("A completed workout needs an id.", nameof(id));
        }

        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(results);

        ImmutableArray<SegmentResult> orderedResults = [.. results];
        EnsureEverySegmentHasItsResult(plan, orderedResults);
        EnsureResultsDoNotOverlap(orderedResults);

        Id = id;
        Plan = plan;
        Results = orderedResults;
    }

    public CompletedWorkoutId Id { get; }

    public WorkoutPlan Plan { get; }

    public IReadOnlyList<SegmentResult> Results { get; }

    public DateTimeOffset StartedAt => Results[0].StartedAt;

    public DateTimeOffset FinishedAt => Results[^1].FinishedAt;

    public TimeSpan ElapsedTime => FinishedAt - StartedAt;

    public TimeSpan ActiveTime => Results.Aggregate(TimeSpan.Zero, (total, result) => total + result.Measurement.ElapsedTime);

    public TimeSpan TransitionTime => ElapsedTime - ActiveTime;

    public TimeSpan TotalTime => Plan.TransitionTiming == TransitionTiming.Included ? ElapsedTime : ActiveTime;

    public Distance TotalDistance => Results.Aggregate(Distance.Zero, (total, result) => total + result.Measurement.Distance);

    public int TotalCalories => Results.Sum(result => result.Measurement.Calories);

    public IReadOnlyList<MachineSummary> SummarizeByMachine()
    {
        return [.. Plan.RequiredMachines.Select(machine => MachineSummary.From(machine, Results.Where(result => result.Machine == machine)))];
    }

    private static void EnsureEverySegmentHasItsResult(WorkoutPlan plan, ImmutableArray<SegmentResult> results)
    {
        if (results.Length != plan.Segments.Count)
        {
            throw new ArgumentException("A completed workout needs exactly one result per planned segment.", nameof(results));
        }

        for (int index = 0; index < results.Length; index++)
        {
            if (results[index] is null || results[index].Segment != plan.Segments[index])
            {
                throw new ArgumentException($"The result at position {index} does not match its planned segment.", nameof(results));
            }
        }
    }

    private static void EnsureResultsDoNotOverlap(ImmutableArray<SegmentResult> results)
    {
        for (int index = 1; index < results.Length; index++)
        {
            if (results[index].StartedAt < results[index - 1].FinishedAt)
            {
                throw new ArgumentException($"The result at position {index} starts before the previous one finishes.", nameof(results));
            }
        }
    }
}
