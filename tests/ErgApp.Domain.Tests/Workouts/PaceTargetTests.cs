using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Domain.Tests.Workouts;

public sealed class PaceTargetTests
{
    private static readonly WorkoutSegment s_row = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(2000)));

    [Fact]
    public void AWrittenPace_KeepsItsTenths_AndHasTwoSecondsEitherSideUnlessSaidOtherwise()
    {
        PaceTarget pace = PaceTarget.Fixed(TimeSpan.FromSeconds(115.47));

        Assert.Equal((PaceTargetKind.Fixed, TimeSpan.FromSeconds(115.4), TimeSpan.FromSeconds(2)), (pace.Kind, pace.Value, pace.Margin));
        Assert.Equal(new PaceBand(TimeSpan.FromSeconds(115.4), TimeSpan.FromSeconds(2)), pace.BandFor(best2KPace: null));
    }

    [Theory]
    [InlineData(40)]
    [InlineData(600)]
    public void APaceOutOfReach_IsRefused(double seconds)
        => Assert.Throws<ArgumentOutOfRangeException>(() => PaceTarget.Fixed(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void FromThe2000m_EachAthleteGetsTheirOwnPace_AndNoneWithoutA2000m()
    {
        PaceTarget easier = PaceTarget.FromBest2K(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(3));

        Assert.Equal(new PaceBand(TimeSpan.FromSeconds(110), TimeSpan.FromSeconds(3)), easier.BandFor(TimeSpan.FromSeconds(105)));
        Assert.Null(easier.BandFor(null));
        Assert.Throws<ArgumentOutOfRangeException>(() => PaceTarget.FromBest2K(TimeSpan.FromSeconds(61)));
        Assert.Throws<ArgumentOutOfRangeException>(() => PaceTarget.FromBest2K(TimeSpan.FromSeconds(2.5)));
        Assert.Throws<ArgumentOutOfRangeException>(() => PaceTarget.FromBest2K(TimeSpan.Zero, TimeSpan.FromSeconds(11)));
    }

    [Fact]
    public void APace_IsJudgedAgainstItsBand_MoreTimeBeingSlower()
    {
        PaceBand band = new(TimeSpan.FromSeconds(115), TimeSpan.FromSeconds(2));

        Assert.Equal(PaceVerdict.OnPace, band.Judge(TimeSpan.FromSeconds(117)));
        Assert.Equal(PaceVerdict.OnPace, band.Judge(TimeSpan.FromSeconds(113)));
        Assert.Equal(PaceVerdict.Slow, band.Judge(TimeSpan.FromSeconds(117.1)));
        Assert.Equal(PaceVerdict.Fast, band.Judge(TimeSpan.FromSeconds(112.9)));
    }

    [Fact]
    public void ATargetPace_IsOnlyForAMachine()
    {
        WorkoutSegment paced = s_row with { PaceTarget = PaceTarget.Fixed(TimeSpan.FromSeconds(115)) };

        Assert.NotNull(paced.PaceTarget);
        Assert.Throws<ArgumentException>(() => new WorkoutSegment(new ManualActivity("Burpees", "burpee"), new RepsTarget(10)) { PaceTarget = PaceTarget.Fixed(TimeSpan.FromSeconds(115)) });
    }

    [Fact]
    public void TheShareOnPace_CountsEachStretchOfTheTraceAtItsOwnPace()
    {
        // Four stretches of 10 s: 1:55 (on), 1:55 (on), 2:05 (slow), 1:40 (fast) per 500 m.
        StrokeTrace trace = new([
            new TracePoint(TimeSpan.Zero, 0, 200, 28, null),
            new TracePoint(TimeSpan.FromSeconds(10), 43, 200, 28, null),
            new TracePoint(TimeSpan.FromSeconds(20), 86, 200, 28, null),
            new TracePoint(TimeSpan.FromSeconds(30), 126, 180, 26, null),
            new TracePoint(TimeSpan.FromSeconds(40), 176, 260, 32, null),
        ]);
        SegmentResult done = new SegmentResult(s_row, DateTimeOffset.UnixEpoch, new SegmentMeasurement(Distance.FromMeters(176), TimeSpan.FromSeconds(40), 10, 28, 210, null))
        {
            Trace = trace,
            PaceBand = new PaceBand(TimeSpan.FromSeconds(115), TimeSpan.FromSeconds(2)),
        };

        Assert.Equal(0.5, done.ShareOnPace);
        Assert.Null((done with { PaceBand = null }).ShareOnPace);
        Assert.Null((done with { Trace = null }).ShareOnPace);
    }

    [Fact]
    public void AWorkoutKeepsThePaceAimedAt_OnlyOnTheMachines()
    {
        WorkoutSegment burpees = new(new ManualActivity("Burpees", "burpee"), new RepsTarget(10));
        WorkoutPlan plan = new(WorkoutPlanId.New(), "Mixto", [new WorkoutBlock([s_row, burpees], rounds: 1)], new ForTimeScoring(TransitionTiming.Included));
        DateTimeOffset at = DateTimeOffset.UnixEpoch;
        CompletedWorkout workout = new(CompletedWorkoutId.New(), plan,
        [
            new SegmentResult(s_row, at, new SegmentMeasurement(Distance.FromMeters(2000), TimeSpan.FromMinutes(8), 30, 26, 180, null)),
            new SegmentResult(burpees, at.AddMinutes(8), SegmentMeasurement.ForManualActivity(TimeSpan.FromMinutes(1), 10)),
        ], at);
        PaceBand band = new(TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));

        CompletedWorkout paced = workout.Paced(_ => band);

        Assert.Equal(band, paced.Results[0].PaceBand);
        Assert.Null(paced.Results[1].PaceBand);
        Assert.Same(workout, workout.Paced(_ => null));
    }
}
