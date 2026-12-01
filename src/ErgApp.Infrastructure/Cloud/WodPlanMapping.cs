using ErgApp.Application.Cloud;
using ErgApp.Contracts.V1.Results;
using ErgApp.Contracts.V1.Wods;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.Infrastructure.Cloud;

/// <summary>
/// The coach's WOD as a plan the app runs and the monitors are programmed with. One block, one round, segments in the
/// coach's order, so the result follows the WOD segment by segment. A WOD this version of the app cannot run (something
/// it does not know) has no plan: it is shown, not started.
/// </summary>
internal static class WodPlanMapping
{
    public static CloudWod ToWod(WodResponse wod) => new(
        wod.Id,
        wod.BoxId,
        wod.Day,
        wod.Title,
        wod.Description,
        wod.Kind == WodKinds.Extra ? CloudWodKind.Extra : CloudWodKind.Daily,
        wod.Attempts == WodAttemptRules.First ? CloudWodAttempts.First : CloudWodAttempts.Best,
        wod.OpensAt,
        wod.ClosesAt,
        PlanOf(wod));

    private static WorkoutPlan? PlanOf(WodResponse wod)
    {
        try
        {
            WorkoutScoring? scoring = wod.Scoring switch
            {
                ResultScorings.ForTime => new ForTimeScoring(wod.TransitionsIncluded ? TransitionTiming.Included : TransitionTiming.Excluded),
                ResultScorings.Intervals => new IntervalsScoring(),
                ResultScorings.Amrap when wod.TimeCapMs is int cap => new AmrapScoring(TimeSpan.FromMilliseconds(cap)),
                _ => null,
            };
            List<WorkoutSegment>? segments = [.. wod.Segments.Select(SegmentOf).OfType<WorkoutSegment>()];
            if (scoring is null || segments.Count != wod.Segments.Count)
            {
                return null;
            }

            return new WorkoutPlan(new WorkoutPlanId(wod.Id), wod.Title, [new WorkoutBlock(segments, rounds: 1)], scoring);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static WorkoutSegment? SegmentOf(WodSegmentDto segment)
    {
        TimeSpan rest = segment.RestAfterMs is int restMs ? TimeSpan.FromMilliseconds(restMs) : TimeSpan.Zero;
        SegmentTarget? target = segment.Target switch
        {
            ResultTargets.Meters => new DistanceTarget(Distance.FromMeters(segment.TargetValue)),
            ResultTargets.Time => new TimeTarget(TimeSpan.FromMilliseconds(segment.TargetValue)),
            ResultTargets.Calories => new CaloriesTarget(segment.TargetValue),
            _ => null,
        };
        if (target is null)
        {
            return null;
        }

        MachineType? machine = segment.Machine switch
        {
            ResultMachines.Row => MachineType.RowErg,
            ResultMachines.Ski => MachineType.SkiErg,
            ResultMachines.Bike => MachineType.BikeErg,
            _ => null,
        };
        WorkoutSegment planned = machine is MachineType erg
            ? new WorkoutSegment(erg, target, rest)
            : !string.IsNullOrWhiteSpace(segment.Activity) ? new WorkoutSegment(new ManualActivity(segment.Activity), target) : throw new ArgumentException("A segment needs a machine or an activity.", nameof(segment));
        return planned with
        {
            TargetStrokeRate = segment.TargetStrokeRate,
            Notes = string.IsNullOrWhiteSpace(segment.Note) ? null : segment.Note,
        };
    }
}
