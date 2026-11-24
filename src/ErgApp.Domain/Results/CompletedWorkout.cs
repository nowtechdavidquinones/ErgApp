using System.Collections.Immutable;

using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.Domain.Results;

public sealed class CompletedWorkout
{
    public CompletedWorkout(CompletedWorkoutId id, WorkoutPlan plan, IEnumerable<SegmentResult> results, DateTimeOffset? clockStartedAt = null)
    {
        if (id == default)
        {
            throw new ArgumentException("A completed workout needs an id.", nameof(id));
        }

        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(results);

        ImmutableArray<SegmentResult> orderedResults = [.. results];
        EnsureResultsFollowThePlan(plan, orderedResults);
        EnsureResultsDoNotOverlap(orderedResults);
        if (clockStartedAt > orderedResults[0].StartedAt)
        {
            throw new ArgumentOutOfRangeException(nameof(clockStartedAt), clockStartedAt, "The clock cannot start after the first segment.");
        }

        Id = id;
        Plan = plan;
        Results = orderedResults;
        StartedAt = clockStartedAt ?? orderedResults[0].StartedAt;
    }

    public CompletedWorkoutId Id { get; }

    public WorkoutPlan Plan { get; }

    public IReadOnlyList<SegmentResult> Results { get; }

    public DateTimeOffset StartedAt { get; }

    public DateTimeOffset FinishedAt => Results[^1].FinishedAt;

    public TimeSpan ElapsedTime => FinishedAt - StartedAt;

    public TimeSpan ActiveTime => Results.Aggregate(TimeSpan.Zero, (total, result) => total + result.Measurement.ElapsedTime);

    public TimeSpan TransitionTime => ElapsedTime - ActiveTime;

    public TimeSpan TotalTime => Plan.TransitionTiming == TransitionTiming.Included ? ElapsedTime : ActiveTime;

    public Distance TotalDistance => Results.Aggregate(Distance.Zero, (total, result) => total + result.Measurement.Distance);

    public int TotalCalories => Results.Sum(result => result.Measurement.Calories);

    public bool IsFinished => !Plan.IsAmrap && Results.Count == Plan.OneRound.Count && !Results[^1].IsPartial;

    public WorkoutScore Score
    {
        get
        {
            int completedSegments = Results.Count(result => !result.IsPartial);
            Distance partialDistance = Results[^1].IsPartial ? Results[^1].Measurement.Distance : Distance.Zero;
            return new WorkoutScore(IsFinished, TotalTime, completedSegments, partialDistance, Plan.OneRound.Count);
        }
    }

    public IReadOnlyList<MachineSummary> SummarizeByMachine()
    {
        return
        [
            .. Plan.RequiredMachines
                .Where(machine => Results.Any(result => result.Machine == machine))
                .Select(machine => MachineSummary.From(machine, Results.Where(result => result.Machine == machine))),
        ];
    }

    private static void EnsureResultsFollowThePlan(WorkoutPlan plan, ImmutableArray<SegmentResult> results)
    {
        if (results.IsEmpty)
        {
            throw new ArgumentException("A completed workout needs at least one result.", nameof(results));
        }

        if (results.Any(result => result is null))
        {
            throw new ArgumentException("A completed workout cannot contain empty results.", nameof(results));
        }

        WorkoutSegment[] expectedSegments = [.. plan.Sequence().Take(results.Length + 1).Select(planned => planned.Segment)];
        if (expectedSegments.Length < results.Length)
        {
            throw new ArgumentException("A completed workout has more results than its plan has segments.", nameof(results));
        }

        for (int index = 0; index < results.Length; index++)
        {
            if (results[index].Segment != expectedSegments[index])
            {
                throw new ArgumentException($"The result at position {index} does not match its planned segment.", nameof(results));
            }
        }

        if (results.Take(results.Length - 1).Any(result => result.IsPartial))
        {
            throw new ArgumentException("Only the last result of a workout can be partial.", nameof(results));
        }

        bool endedEarly = results[^1].IsPartial || results.Length < plan.OneRound.Count;
        if (endedEarly && plan.Scoring.TimeCap is null)
        {
            throw new ArgumentException("Only a workout with a time cap can end before its last segment.", nameof(results));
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
