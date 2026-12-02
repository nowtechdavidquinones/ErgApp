using ErgApp.Server.Domain.Results;

namespace ErgApp.Server.Domain.Wods;

/// <summary>What a segment of a shared plan asks for: a box's WOD or a contest between friends.</summary>
public interface IPlannedSegment
{
    ErgMachine? Machine { get; }

    string? Activity { get; }

    SegmentTargetKind TargetKind { get; }

    /// <summary>Meters, milliseconds, calories or repetitions; zero for an activity without a target.</summary>
    int TargetValue { get; }

    /// <summary>The load of an activity off the machines, in kilograms.</summary>
    double? LoadKilograms { get; }

    /// <summary>The highest average stroke rate allowed on the machine; above it the result stays out of the ranking.</summary>
    int? StrokeRateCap { get; }
}

/// <summary>
/// Whether a result follows a plan everyone does the same way, and whether a new plan is still the same work: the same
/// rules for a box's WOD and for a contest between friends.
/// </summary>
public static class PlanFollowing
{
    /// <summary>Same scoring, and each segment on the same machine (or the same activity) with the same target.</summary>
    public static bool IsFollowedBy(ResultScoring scoring, bool transitionsIncluded, IReadOnlyList<IPlannedSegment> plan, ResultInput result)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(result);
        if (result.Scoring != scoring || result.TransitionsIncluded != transitionsIncluded || result.PlannedSegments != plan.Count)
        {
            return false;
        }

        IReadOnlyList<SegmentInput> done = result.Segments ?? [];
        if (scoring != ResultScoring.Amrap && done.Count > plan.Count)
        {
            return false;
        }

        for (int index = 0; index < done.Count; index++)
        {
            if (!IsDoneBy(plan[index % plan.Count], done[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// A segment on a machine done at a higher average stroke rate than the plan's cap for it: the result is still the
    /// athlete's and adds to the box's accumulated challenges, but it stays out of that plan's ranking.
    /// </summary>
    public static bool BreaksRateCap(IReadOnlyList<IPlannedSegment> plan, ResultInput result)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(result);
        IReadOnlyList<SegmentInput> done = result.Segments ?? [];
        return plan.Count > 0 && done.Select((segment, index) => (Segment: segment, Planned: plan[index % plan.Count]))
            .Any(pair => pair.Segment.Machine is not null && pair.Planned.StrokeRateCap is int cap && pair.Segment.AverageStrokeRate > cap);
    }

    /// <summary>The same work as a segment the plan already has: what has been done for it still stands.</summary>
    public static bool SameWork(IPlannedSegment planned, WodSegmentInput other)
    {
        ArgumentNullException.ThrowIfNull(planned);
        ArgumentNullException.ThrowIfNull(other);
        return planned.Machine == other.Machine && planned.TargetKind == other.TargetKind && planned.TargetValue == (other.TargetKind == SegmentTargetKind.None ? 0 : other.TargetValue)
            && string.Equals(planned.Activity, other.Machine is null ? other.Activity?.Trim() : null, StringComparison.OrdinalIgnoreCase)
            && planned.LoadKilograms == (other.Machine is null ? other.LoadKilograms : null)
            && planned.StrokeRateCap == (other.Machine is null ? null : other.StrokeRateCap);
    }

    /// <summary>Intervals never count the changes of machine, an AMRAP always does, a for-time workout as planned.</summary>
    public static bool TransitionsCount(WodInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return input.Scoring != ResultScoring.Intervals && (input.Scoring == ResultScoring.Amrap || input.TransitionsIncluded);
    }

    private static bool IsDoneBy(IPlannedSegment planned, SegmentInput done)
        => planned.Machine == done.Machine && planned.TargetKind == done.TargetKind && planned.TargetValue == (done.TargetKind == SegmentTargetKind.None ? 0 : done.TargetValue)
            && (planned.Machine is not null || string.Equals(planned.Activity, done.Activity?.Trim(), StringComparison.OrdinalIgnoreCase));
}
