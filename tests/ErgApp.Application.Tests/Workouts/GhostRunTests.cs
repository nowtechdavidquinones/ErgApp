using ErgApp.Application.Workouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Tests.Workouts;

public sealed class GhostRunTests
{
    private static readonly DateTimeOffset s_at = new(2026, 12, 1, 18, 0, 0, TimeSpan.Zero);
    private static readonly StrokeTrace s_trace = new([new TracePoint(TimeSpan.Zero, 0, 0, 0, null), new TracePoint(TimeSpan.FromSeconds(10), 40, 200, 28, null), new TracePoint(TimeSpan.FromSeconds(20), 100, 260, 30, null)]);

    private static WorkoutPlan TwoK(string name = "2k") => new(WorkoutPlanId.New(), name, [new WorkoutBlock([new WorkoutSegment(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(2000)))], rounds: 1)], new ForTimeScoring(TransitionTiming.Included));

    private static CompletedWorkout Done(WorkoutPlan plan, int seconds, StrokeTrace? trace, int daysAgo = 1)
    {
        DateTimeOffset at = s_at.AddDays(-daysAgo);
        SegmentResult result = new(plan.Segments[0], at, new SegmentMeasurement(Distance.FromMeters(2000), TimeSpan.FromSeconds(seconds), 100, 28, 250, null)) { Trace = trace };
        return new CompletedWorkout(CompletedWorkoutId.New(), plan, [result], at);
    }

    [Fact]
    public void ARunWithoutATrace_CannotBeRacedAgainst()
    {
        WorkoutPlan plan = TwoK();
        StrokeTrace onePoint = new([new TracePoint(TimeSpan.FromSeconds(3), 10, 150, 24, null)]);

        Assert.Null(GhostRun.From(Done(plan, 420, null)));
        Assert.Null(GhostRun.From(Done(plan, 420, onePoint)));
        Assert.NotNull(GhostRun.From(Done(plan, 420, s_trace)));
    }

    [Fact]
    public void TheMetres_AreInBetweenTwoPointsOfTheTrace_AndStayAtTheLastOnceItFinished()
    {
        GhostRun ghost = GhostRun.From(Done(TwoK(), 420, s_trace))!;

        Assert.Equal(0, ghost.MetersAt(1, TimeSpan.FromSeconds(-1)));
        Assert.Equal(20, ghost.MetersAt(1, TimeSpan.FromSeconds(5)));
        Assert.Equal(70, ghost.MetersAt(1, TimeSpan.FromSeconds(15)));
        Assert.Equal(100, ghost.MetersAt(1, TimeSpan.FromSeconds(90)));
    }

    [Fact]
    public void ASegmentItHasNoTraceFor_IsNotRaced()
    {
        GhostRun ghost = GhostRun.From(Done(TwoK(), 420, s_trace))!;

        Assert.Null(ghost.MetersAt(0, TimeSpan.FromSeconds(5)));
        Assert.Null(ghost.MetersAt(2, TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void TheBest_IsTheFastestRunOfTheSameWork_ThatHasATrace()
    {
        WorkoutPlan plan = TwoK();
        WorkoutPlan sameWorkOtherName = TwoK("Test 2000");
        CompletedWorkout slow = Done(plan, 430, s_trace, daysAgo: 3);
        CompletedWorkout fast = Done(sameWorkOtherName, 415, s_trace, daysAgo: 2);
        CompletedWorkout fastestButUntraced = Done(plan, 400, null);
        WorkoutPlan otherWork = new(WorkoutPlanId.New(), "5k", [new WorkoutBlock([new WorkoutSegment(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(5000)))], rounds: 1)], new ForTimeScoring(TransitionTiming.Included));
        CompletedWorkout other = Done(otherWork, 300, s_trace);

        GhostRun? best = GhostRun.BestFor(plan, [slow, fast, fastestButUntraced, other]);

        Assert.Same(fast, best?.Workout);
        Assert.Null(GhostRun.BestFor(plan, [fastestButUntraced, other]));
    }

    [Fact]
    public void WhenItReachedSomeMetres_IsInBetweenTwoPoints_AndNothingPastWhereItGot()
    {
        GhostRun ghost = GhostRun.From(Done(TwoK(), 420, s_trace))!;

        Assert.Equal(TimeSpan.Zero, ghost.TimeAt(1, 0));
        Assert.Equal(TimeSpan.FromSeconds(5), ghost.TimeAt(1, 20));
        Assert.Equal(TimeSpan.FromSeconds(15), ghost.TimeAt(1, 70));
        Assert.Null(ghost.TimeAt(1, 120));
        Assert.Null(ghost.TimeAt(2, 10));
    }

    [Fact]
    public void ABikeOrASkiRun_IsRacedJustTheSame()
    {
        WorkoutPlan bike = new(WorkoutPlanId.New(), "Bike 4k", [new WorkoutBlock([new WorkoutSegment(MachineType.BikeErg, new DistanceTarget(Distance.FromMeters(4000)))], rounds: 1)], new ForTimeScoring(TransitionTiming.Included));

        GhostRun? ghost = GhostRun.BestFor(bike, [Done(bike, 400, s_trace)]);

        Assert.Equal(70, ghost!.MetersAt(1, TimeSpan.FromSeconds(15)));
    }
}
