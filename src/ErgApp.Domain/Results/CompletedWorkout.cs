using System.Collections.Immutable;

using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.Domain.Results;

public sealed class CompletedWorkout
{
    public CompletedWorkout(
        CompletedWorkoutId id,
        WorkoutPlan plan,
        IEnumerable<SegmentResult> results,
        DateTimeOffset? clockStartedAt = null,
        bool isInterrupted = false)
    {
        if (id == default)
        {
            throw new ArgumentException("A completed workout needs an id.", nameof(id));
        }

        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(results);

        ImmutableArray<SegmentResult> orderedResults = [.. results];
        EnsureResultsFollowThePlan(plan, orderedResults, isInterrupted);
        EnsureResultsDoNotOverlap(orderedResults);
        if (clockStartedAt > orderedResults[0].StartedAt)
        {
            throw new ArgumentOutOfRangeException(nameof(clockStartedAt), clockStartedAt, "The clock cannot start after the first segment.");
        }

        Id = id;
        Plan = plan;
        Results = orderedResults;
        IsInterrupted = isInterrupted;
        StartedAt = clockStartedAt ?? orderedResults[0].StartedAt;
    }

    public CompletedWorkoutId Id { get; }

    public WorkoutPlan Plan { get; }

    public IReadOnlyList<SegmentResult> Results { get; }

    public DateTimeOffset StartedAt { get; }

    public bool IsInterrupted { get; }

    /// <summary>Typed in by hand from the monitor's screen, for when Bluetooth could not be used.</summary>
    public bool IsManualEntry { get; init; }

    /// <summary>The photo of the monitor's screen that backs a result typed in by hand, if one was taken.</summary>
    public string? PhotoFileName { get; init; }

    /// <summary>The box's WOD it was done for, if any.</summary>
    public WodLink? Wod { get; init; }

    /// <summary>The contest between friends it was done for, if any.</summary>
    public ContestLink? Contest { get; init; }

    /// <summary>Done scaled, not as prescribed (Rx): the WOD's ranking puts Rx first.</summary>
    public bool IsScaled { get; init; }

    /// <summary>Kept out of every ranking by its owner; it stays in the history.</summary>
    public bool IsHidden { get; init; }

    /// <summary>What it was done for, if anything: a WOD or a contest.</summary>
    public SharedPlanLink? DoneForLink => (SharedPlanLink?)Wod ?? Contest;

    /// <summary>The same workout, done for that WOD or contest.</summary>
    public CompletedWorkout DoneFor(SharedPlanLink link) => Copy(link as WodLink, link as ContestLink, IsScaled, IsHidden);

    /// <summary>The same workout, done scaled or as prescribed.</summary>
    public CompletedWorkout Scaled(bool scaled) => Copy(Wod, Contest, scaled, IsHidden);

    /// <summary>The same workout, kept out of the rankings or shown in them.</summary>
    public CompletedWorkout Hidden(bool hidden) => Copy(Wod, Contest, IsScaled, hidden);

    /// <summary>The same workout with what the phone recorded inside each segment on a machine.</summary>
    public CompletedWorkout Traced(Func<SegmentResult, StrokeTrace?> traceOf)
    {
        ArgumentNullException.ThrowIfNull(traceOf);
        List<SegmentResult> traced = [.. Results.Select(result => traceOf(result) is StrokeTrace trace ? result with { Trace = trace } : result)];
        return traced.SequenceEqual(Results) ? this : Copy(Wod, Contest, IsScaled, IsHidden, traced);
    }

    /// <summary>The same workout with the pace each machine segment aimed at, as it was worked out for the athlete.</summary>
    public CompletedWorkout Paced(Func<SegmentResult, PaceBand?> bandOf)
    {
        ArgumentNullException.ThrowIfNull(bandOf);
        List<SegmentResult> paced = [.. Results.Select(result => result.Machine is not null && bandOf(result) is PaceBand band ? result with { PaceBand = band } : result)];
        return paced.SequenceEqual(Results) ? this : Copy(Wod, Contest, IsScaled, IsHidden, paced);
    }

    /// <summary>The same workout with the power each machine segment aimed at, as it was worked out for the athlete.</summary>
    public CompletedWorkout Powered(Func<SegmentResult, PowerBand?> bandOf)
    {
        ArgumentNullException.ThrowIfNull(bandOf);
        List<SegmentResult> powered = [.. Results.Select(result => result.Machine is not null && bandOf(result) is PowerBand band ? result with { PowerBand = band } : result)];
        return powered.SequenceEqual(Results) ? this : Copy(Wod, Contest, IsScaled, IsHidden, powered);
    }

    private CompletedWorkout Copy(WodLink? wod, ContestLink? contest, bool scaled, bool hidden, IEnumerable<SegmentResult>? results = null) => new(Id, Plan, results ?? Results, StartedAt, IsInterrupted)
    {
        IsManualEntry = IsManualEntry,
        PhotoFileName = PhotoFileName,
        Wod = wod,
        Contest = contest,
        IsScaled = scaled,
        IsHidden = hidden,
    };

    public DateTimeOffset FinishedAt => Results[^1].FinishedAt;

    public TimeSpan ElapsedTime => FinishedAt - StartedAt;

    public TimeSpan ActiveTime => Results.Aggregate(TimeSpan.Zero, (total, result) => total + result.Measurement.ElapsedTime);

    public TimeSpan TransitionTime => ElapsedTime - ActiveTime;

    public TimeSpan TotalTime => Plan.TransitionTiming == TransitionTiming.Included ? ElapsedTime : ActiveTime;

    public Distance TotalDistance => Results.Aggregate(Distance.Zero, (total, result) => total + result.Measurement.Distance);

    public int TotalCalories => Results.Sum(result => result.Measurement.Calories);

    public bool IsFinished => !IsInterrupted && !Plan.IsAmrap && Results.Count == Plan.OneRound.Count && !Results[^1].IsPartial;

    /// <summary>
    /// A segment on a machine went above its cadence cap: done for a WOD or contest, it stays out of the ranking (the
    /// server decides; the phone says so at once).
    /// </summary>
    public bool BrokeRateCap => Results.Any(result => result.Segment.Machine is not null && result.Segment.IsBrokenBy(result.Measurement.AverageStrokeRate));

    public WorkoutScore Score
    {
        get
        {
            int completedSegments = Results.Count(result => !result.IsPartial);
            SegmentWork partialWork = Results[^1].IsPartial ? SegmentWork.Of(Results[^1]) : SegmentWork.None;
            return new WorkoutScore(IsFinished, TotalTime, completedSegments, partialWork, Plan.OneRound.Count);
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

    private static void EnsureResultsFollowThePlan(WorkoutPlan plan, ImmutableArray<SegmentResult> results, bool isInterrupted)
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
        if (endedEarly && plan.Scoring.TimeCap is null && !isInterrupted)
        {
            throw new ArgumentException("Only a workout with a time cap or an interrupted one can end before its last segment.", nameof(results));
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
