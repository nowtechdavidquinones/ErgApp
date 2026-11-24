using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Domain.Tests.Results;

public sealed class CompletedWorkoutRoundsTests
{
    private static readonly DateTimeOffset s_start = new(2026, 11, 24, 18, 0, 0, TimeSpan.Zero);
    private static readonly WorkoutSegment s_ski = new(MachineType.SkiErg, new DistanceTarget(Distance.FromMeters(500)));
    private static readonly WorkoutSegment s_run = new(new ManualActivity("Correr"), new DistanceTarget(Distance.FromMeters(500)));
    private static readonly WorkoutSegment s_row = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500)));

    [Fact]
    public void ForTime_WithEveryRoundDone_IsFinishedAndScoredByTime()
    {
        WorkoutPlan plan = Plan(new ForTimeScoring(TransitionTiming.Included), rounds: 2);

        CompletedWorkout workout = Completed(plan, Results(s_ski, s_run, s_row, s_ski, s_run, s_row));

        Assert.True(workout.IsFinished);
        Assert.Equal(new WorkoutScore(true, workout.TotalTime, 6, SegmentWork.None, 6), workout.Score);
    }

    [Fact]
    public void ForTime_WithoutCap_MissingSegments_Throws()
    {
        WorkoutPlan plan = Plan(new ForTimeScoring(TransitionTiming.Included), rounds: 2);

        Assert.Throws<ArgumentException>(() => Completed(plan, Results(s_ski, s_run, s_row)));
    }

    [Fact]
    public void ForTime_CutByTheTimeCap_IsNotFinishedAndKeepsThePartialMeters()
    {
        WorkoutPlan plan = Plan(new ForTimeScoring(TransitionTiming.Included, TimeSpan.FromMinutes(5)), rounds: 2);
        SegmentResult[] results = [.. Results(s_ski, s_run, s_row, s_ski).SkipLast(1), Partial(s_ski, s_start.AddMinutes(30), 320)];

        CompletedWorkout workout = Completed(plan, results);

        Assert.False(workout.IsFinished);
        Assert.Equal(3, workout.Score.CompletedSegments);
        Assert.Equal(new SegmentWork(320, WorkUnit.Meters), workout.Score.PartialWork);
    }

    [Fact]
    public void Amrap_CountsRoundsSegmentsAndPartialMeters()
    {
        WorkoutPlan plan = Plan(new AmrapScoring(TimeSpan.FromMinutes(20)), rounds: 1);
        SegmentResult[] results = [.. Results(s_ski, s_run, s_row, s_ski, s_run, s_row, s_ski, s_run), Partial(s_row, s_start.AddHours(1), 210)];

        CompletedWorkout workout = Completed(plan, results);

        Assert.False(workout.IsFinished);
        Assert.Equal(2, workout.Score.CompletedRounds);
        Assert.Equal(2, workout.Score.CompletedSegmentsInRound);
        Assert.Equal(new SegmentWork(210, WorkUnit.Meters), workout.Score.PartialWork);
    }

    [Fact]
    public void Results_ThatDoNotFollowTheSequence_Throw()
    {
        WorkoutPlan plan = Plan(new AmrapScoring(TimeSpan.FromMinutes(20)), rounds: 1);

        Assert.Throws<ArgumentException>(() => Completed(plan, Results(s_ski, s_row)));
    }

    [Fact]
    public void ForTime_EndingBeforeTheLastSegmentWithoutATimeCap_Throws()
    {
        WorkoutPlan plan = Plan(new ForTimeScoring(TransitionTiming.Included), rounds: 1);

        Assert.Throws<ArgumentException>(() => Completed(plan, Results(s_ski, s_run)));
    }

    [Fact]
    public void Interrupted_KeepsWhatWasDoneAndIsNeverFinished()
    {
        WorkoutPlan plan = Plan(new ForTimeScoring(TransitionTiming.Included), rounds: 1);

        CompletedWorkout workout = new(CompletedWorkoutId.New(), plan, Results(s_ski, s_run), isInterrupted: true);

        Assert.True(workout.IsInterrupted);
        Assert.False(workout.IsFinished);
        Assert.Equal(2, workout.Score.CompletedSegments);
        Assert.Equal(Distance.FromMeters(500), workout.TotalDistance);
    }

    [Fact]
    public void Interrupted_AfterEverySegment_IsStillNotFinished()
    {
        WorkoutPlan plan = Plan(new ForTimeScoring(TransitionTiming.Included), rounds: 1);

        CompletedWorkout workout = new(CompletedWorkoutId.New(), plan, Results(s_ski, s_run, s_row), isInterrupted: true);

        Assert.False(workout.IsFinished);
    }

    [Fact]
    public void APartialResult_BeforeTheLast_Throws()
    {
        WorkoutPlan plan = Plan(new AmrapScoring(TimeSpan.FromMinutes(20)), rounds: 1);
        SegmentResult[] results = [Partial(s_ski, s_start, 100), .. Results(s_run, s_row).Select(result => Shift(result, TimeSpan.FromMinutes(10)))];

        Assert.Throws<ArgumentException>(() => Completed(plan, results));
    }

    [Fact]
    public void ManualSegments_AddTimeButNoDistanceNorMachineSummary()
    {
        WorkoutPlan plan = Plan(new ForTimeScoring(TransitionTiming.Included), rounds: 1);

        CompletedWorkout workout = Completed(plan, Results(s_ski, s_run, s_row));

        Assert.Equal(Distance.FromMeters(1000), workout.TotalDistance);
        Assert.Equal([MachineType.SkiErg, MachineType.RowErg], workout.SummarizeByMachine().Select(summary => summary.Machine));
        Assert.Null(workout.Results[1].AveragePace);
    }

    [Fact]
    public void SummarizeByMachine_SkipsMachinesTheTimeCapNeverReached()
    {
        WorkoutPlan plan = Plan(new AmrapScoring(TimeSpan.FromMinutes(5)), rounds: 1);

        CompletedWorkout workout = Completed(plan, [Partial(s_ski, s_start, 400)]);

        Assert.Equal([MachineType.SkiErg], workout.SummarizeByMachine().Select(summary => summary.Machine));
    }

    [Fact]
    public void BestFirst_PutsFinishersFirstByTimeThenTheMostWork()
    {
        WorkoutScore fast = new(true, TimeSpan.FromMinutes(10), 6, SegmentWork.None, 3);
        WorkoutScore slow = new(true, TimeSpan.FromMinutes(12), 6, SegmentWork.None, 3);
        WorkoutScore cappedFar = new(false, TimeSpan.FromMinutes(15), 5, Meters(300), 3);
        WorkoutScore cappedNear = new(false, TimeSpan.FromMinutes(15), 5, Meters(100), 3);
        WorkoutScore cappedEarly = new(false, TimeSpan.FromMinutes(15), 4, Meters(450), 3);

        WorkoutScore[] ranking = [.. new[] { cappedEarly, slow, cappedNear, fast, cappedFar }.Order(WorkoutScore.BestFirst)];

        Assert.Equal([fast, slow, cappedFar, cappedNear, cappedEarly], ranking);
    }

    [Fact]
    public void Amrap_CutInACaloriesSegment_CountsThePartialCalories()
    {
        WorkoutSegment bikeCalories = new(MachineType.BikeErg, new CaloriesTarget(20));
        WorkoutPlan plan = new(WorkoutPlanId.New(), "Box", [new WorkoutBlock([s_ski, bikeCalories], 1)], new AmrapScoring(TimeSpan.FromMinutes(10)));
        SegmentResult partialBike = new(bikeCalories, s_start.AddMinutes(3), new SegmentMeasurement(Distance.FromMeters(600), TimeSpan.FromMinutes(1), 12, 70, 250, null), isPartial: true);

        CompletedWorkout workout = Completed(plan, [Result(s_ski, s_start), partialBike]);

        Assert.Equal(new SegmentWork(12, WorkUnit.Calories), workout.Score.PartialWork);
    }

    private static SegmentWork Meters(int meters)
    {
        return new SegmentWork(meters, WorkUnit.Meters);
    }

    private static WorkoutPlan Plan(WorkoutScoring scoring, int rounds)
    {
        return new WorkoutPlan(WorkoutPlanId.New(), "Box", [new WorkoutBlock([s_ski, s_run, s_row], rounds)], scoring);
    }

    private static CompletedWorkout Completed(WorkoutPlan plan, IEnumerable<SegmentResult> results)
    {
        return new CompletedWorkout(CompletedWorkoutId.New(), plan, results);
    }

    private static SegmentResult[] Results(params WorkoutSegment[] segments)
    {
        return [.. segments.Select((segment, index) => Result(segment, s_start.AddMinutes(3 * index)))];
    }

    private static SegmentResult Result(WorkoutSegment segment, DateTimeOffset startedAt)
    {
        SegmentMeasurement measurement = segment.IsManual
            ? SegmentMeasurement.ForManualActivity(TimeSpan.FromMinutes(2))
            : new SegmentMeasurement(Distance.FromMeters(500), TimeSpan.FromMinutes(2), 25, 28, 200, null);
        return new SegmentResult(segment, startedAt, measurement);
    }

    private static SegmentResult Partial(WorkoutSegment segment, DateTimeOffset startedAt, int meters)
    {
        return new SegmentResult(segment, startedAt, new SegmentMeasurement(Distance.FromMeters(meters), TimeSpan.FromMinutes(1), 10, 28, 200, null), isPartial: true);
    }

    private static SegmentResult Shift(SegmentResult result, TimeSpan offset)
    {
        return new SegmentResult(result.Segment, result.StartedAt + offset, result.Measurement, result.IsPartial);
    }
}
