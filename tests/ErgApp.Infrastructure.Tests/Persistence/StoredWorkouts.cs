using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Infrastructure.Tests.Persistence;

internal static class StoredWorkouts
{
    private static readonly WorkoutSegment s_ski = new(MachineType.SkiErg, new DistanceTarget(Distance.FromMeters(500)));
    private static readonly WorkoutSegment s_run = new(new ManualActivity("Correr"), new DistanceTarget(Distance.FromMeters(400)));
    private static readonly WorkoutSegment s_bike = new(MachineType.BikeErg, new CaloriesTarget(20));
    private static readonly WorkoutSegment s_row = new(MachineType.RowErg, new TimeTarget(TimeSpan.FromMinutes(1)));

    public static CompletedWorkout ForTime(DateTimeOffset clockStartedAt)
    {
        WorkoutPlan plan = new(
            WorkoutPlanId.New(),
            "Chipper",
            [new WorkoutBlock([s_ski, s_run, s_bike], rounds: 2), new WorkoutBlock([s_row], rounds: 1)],
            new ForTimeScoring(TransitionTiming.Excluded, TimeSpan.FromMinutes(30)));

        return Completed(plan, clockStartedAt, plan.OneRound.Count, cutLast: false);
    }

    public static CompletedWorkout AmrapCutInTheBike(DateTimeOffset clockStartedAt)
    {
        WorkoutPlan plan = new(WorkoutPlanId.New(), "AMRAP 12", [new WorkoutBlock([s_ski, s_run, s_bike], rounds: 1)], new AmrapScoring(TimeSpan.FromMinutes(12)));

        return Completed(plan, clockStartedAt, segments: 6, cutLast: true);
    }

    public static CompletedWorkout ThirtyThirtyIntervals(DateTimeOffset clockStartedAt)
    {
        WorkoutSegment thirtyOn = new(MachineType.RowErg, new TimeTarget(TimeSpan.FromSeconds(30)), restAfter: TimeSpan.FromSeconds(30));
        WorkoutPlan plan = new(WorkoutPlanId.New(), "30/30", [new WorkoutBlock([thirtyOn], rounds: 4)], new IntervalsScoring());
        return Completed(plan, clockStartedAt, plan.OneRound.Count, cutLast: false);
    }

    public static CompletedWorkout LongBikeWithSplitsCadenceAndDetails(DateTimeOffset clockStartedAt)
    {
        WorkoutSegment bike = new(MachineType.BikeErg, new TimeTarget(TimeSpan.FromHours(2))) { TargetStrokeRate = 85, StrokeRateCap = 95, Split = new TimeTarget(TimeSpan.FromMinutes(10)), Notes = "Zona 2, nariz", PaceTarget = PaceTarget.Fixed(TimeSpan.FromSeconds(122.5), TimeSpan.FromSeconds(3)) };
        WorkoutPlan plan = new(WorkoutPlanId.New(), "2 h bici", [new WorkoutBlock([bike], rounds: 1)], new ForTimeScoring(TransitionTiming.Included));
        SegmentMeasurement measurement = new SegmentMeasurement(Distance.FromMeters(60000), TimeSpan.FromHours(2), 1500, 86, 210, 140)
        {
            Details = new SegmentDetails(strokeCount: 10300, maximumWatts: 480, maximumHeartRate: 171, dragFactor: 95),
            Splits = [.. Enumerable.Range(1, 12).Select(number => new SplitMeasurement(number, Distance.FromMeters(5000), TimeSpan.FromMinutes(10), 86, 210 + number, 125, number == 3 ? null : 140))],
        };
        StrokeTrace trace = new(Enumerable.Range(0, 7200).Select(second => new TracePoint(TimeSpan.FromSeconds(second), second * 8, 200 + (second % 20), 86, second % 60 == 0 ? null : 140)));
        return new CompletedWorkout(CompletedWorkoutId.New(), plan, [new SegmentResult(bike, clockStartedAt, measurement) { Trace = trace, PaceBand = new PaceBand(TimeSpan.FromSeconds(122.5), TimeSpan.FromSeconds(3)) }], clockStartedAt);
    }

    public static CompletedWorkout InterruptedAfterTwoSegments(DateTimeOffset clockStartedAt)
    {
        WorkoutPlan plan = new(WorkoutPlanId.New(), "Cortado", [new WorkoutBlock([s_ski, s_run, s_bike], rounds: 1)], new ForTimeScoring(TransitionTiming.Included));
        return Completed(plan, clockStartedAt, segments: 2, cutLast: false, isInterrupted: true);
    }

    private static CompletedWorkout Completed(WorkoutPlan plan, DateTimeOffset clockStartedAt, int segments, bool cutLast, bool isInterrupted = false)
    {
        DateTimeOffset startedAt = clockStartedAt.AddSeconds(5);
        List<SegmentResult> results = [];
        foreach (PlannedSegment planned in plan.Sequence().Take(segments))
        {
            bool isPartial = cutLast && results.Count == segments - 1;
            SegmentMeasurement measurement = planned.Segment.IsManual
                ? SegmentMeasurement.ForManualActivity(TimeSpan.FromSeconds(95))
                : new SegmentMeasurement(Distance.FromMeters(480 + planned.Position), TimeSpan.FromSeconds(100.25), 21, 30, 245, planned.Position % 2 == 0 ? 150 : null);
            results.Add(new SegmentResult(planned.Segment, startedAt, measurement, isPartial));
            startedAt = startedAt.AddMinutes(2);
        }

        return new CompletedWorkout(CompletedWorkoutId.New(), plan, results, clockStartedAt, isInterrupted);
    }
}
