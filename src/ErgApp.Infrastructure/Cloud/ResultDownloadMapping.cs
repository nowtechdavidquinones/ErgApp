using ErgApp.Contracts.V1.Results;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Infrastructure.Cloud;

/// <summary>
/// A result from the server back into the phone's history, for a new phone or a reinstalled app. The plan is rebuilt
/// from what was done (one round for an AMRAP); a result this version cannot rebuild is left on the server.
/// </summary>
internal static class ResultDownloadMapping
{
    public static CompletedWorkout? ToWorkout(ResultResponse result)
    {
        ArgumentNullException.ThrowIfNull(result);
        try
        {
            ResultSummaryResponse summary = result.Summary;
            List<WorkoutSegment> done = [];
            foreach (ResultSegmentDto segment in result.Segments)
            {
                if (SegmentOf(segment) is not WorkoutSegment planned)
                {
                    return null;
                }

                done.Add(planned);
            }

            if (done.Count == 0)
            {
                return null;
            }

            TransitionTiming timing = result.TransitionsIncluded ? TransitionTiming.Included : TransitionTiming.Excluded;
            bool isAmrap = summary.Scoring == ResultScorings.Amrap;
            int roundLength = isAmrap ? Math.Clamp(summary.PlannedSegments, 1, done.Count) : done.Count;
            WorkoutScoring scoring = summary.Scoring switch
            {
                ResultScorings.Intervals => new IntervalsScoring(),
                ResultScorings.Amrap => new AmrapScoring(TimeSpan.FromMilliseconds(Math.Max(summary.TotalTimeMs, 60_000))),
                _ => new ForTimeScoring(timing),
            };
            WorkoutPlan plan = new(WorkoutPlanId.New(), summary.Name, [new WorkoutBlock(done.Take(roundLength), rounds: 1)], scoring);
            List<SegmentResult> results = [.. result.Segments.Select((segment, index) => new SegmentResult(
                plan.OneRound[index % plan.OneRound.Count].Segment,
                segment.StartedAt,
                new SegmentMeasurement(
                    Distance.FromMeters(segment.Meters),
                    TimeSpan.FromMilliseconds(Math.Max(segment.ElapsedMs, 1)),
                    segment.Calories,
                    segment.AverageStrokeRate,
                    segment.AverageWatts,
                    segment.AverageHeartRate)
                {
                    Details = new SegmentDetails(segment.StrokeCount, segment.MaximumWatts, segment.MaximumHeartRate, segment.DragFactor, TechniqueMapping.FromText(segment.Technique)),
                    Repetitions = segment.Repetitions,
                },
                segment.IsPartial))];
            return new CompletedWorkout(new CompletedWorkoutId(summary.Id), plan, results, summary.StartedAt, result.IsInterrupted)
            {
                IsManualEntry = summary.Origin == ResultOrigins.Manual,
                IsScaled = summary.Scaled,
                IsHidden = summary.Hidden,
            };
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static WorkoutSegment? SegmentOf(ResultSegmentDto segment)
    {
        SegmentTarget? target = segment.Target switch
        {
            ResultTargets.Meters when segment.TargetValue > 0 => new DistanceTarget(Distance.FromMeters(segment.TargetValue)),
            ResultTargets.Time when segment.TargetValue > 0 => new TimeTarget(TimeSpan.FromMilliseconds(segment.TargetValue)),
            ResultTargets.Calories when segment.TargetValue > 0 => new CaloriesTarget(segment.TargetValue),
            ResultTargets.Repetitions when segment.TargetValue is > 0 and <= RepsTarget.Maximum => new RepsTarget(segment.TargetValue),
            _ => null,
        };
        MachineType? machine = segment.Machine switch
        {
            ResultMachines.Row => MachineType.RowErg,
            ResultMachines.Ski => MachineType.SkiErg,
            ResultMachines.Bike => MachineType.BikeErg,
            _ => null,
        };
        return target is null ? null
            : machine is MachineType erg ? new WorkoutSegment(erg, target)
            : !string.IsNullOrWhiteSpace(segment.Activity)
                ? new WorkoutSegment(new ManualActivity(segment.Activity, Movements.Find(segment.Movement)?.Code), target) { LoadKilograms = segment.LoadKg is > 0 and <= WorkoutSegment.MaximumLoadKilograms ? segment.LoadKg : null }
            : null;
    }
}
