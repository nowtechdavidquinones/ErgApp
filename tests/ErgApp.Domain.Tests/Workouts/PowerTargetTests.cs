using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Domain.Tests.Workouts;

public sealed class PowerTargetTests
{
    private static readonly WorkoutSegment s_bike = new(MachineType.BikeErg, new TimeTarget(TimeSpan.FromMinutes(5)));

    [Fact]
    public void WattsWrittenDown_AreTheSameForEveryone_WithFivePercentEitherSideUnlessSaidOtherwise()
    {
        PowerTarget watts = PowerTarget.Fixed(200);

        Assert.Equal((PowerTargetKind.Fixed, 200, 5), (watts.Kind, watts.Value, watts.MarginPercent));
        Assert.Equal(new PowerBand(200, 5), watts.BandFor(ftp: null));
        Assert.Equal((190, 210), (watts.BandFor(null)!.Lowest, watts.BandFor(null)!.Highest));
        Assert.Throws<ArgumentOutOfRangeException>(() => PowerTarget.Fixed(10));
        Assert.Throws<ArgumentOutOfRangeException>(() => PowerTarget.Fixed(2500));
        Assert.Throws<ArgumentOutOfRangeException>(() => PowerTarget.Fixed(200, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => PowerTarget.Fixed(200, 25));
    }

    [Fact]
    public void AShareOfTheFtp_GivesEachAthleteTheirOwnWatts_AndNoneWithoutAnFtp()
    {
        PowerTarget threshold = PowerTarget.FromFtp(85, 10);

        Assert.Equal(new PowerBand(213, 10), threshold.BandFor(250));
        Assert.Null(threshold.BandFor(null));
        Assert.Null(threshold.BandFor(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => PowerTarget.FromFtp(20));
        Assert.Throws<ArgumentOutOfRangeException>(() => PowerTarget.FromFtp(210));
    }

    [Fact]
    public void Watts_AreJudgedAgainstTheirBand_FewerBeingSlower()
    {
        PowerBand band = new(200, 5);

        Assert.Equal(PaceVerdict.OnPace, band.Judge(190));
        Assert.Equal(PaceVerdict.OnPace, band.Judge(210));
        Assert.Equal(PaceVerdict.Slow, band.Judge(189));
        Assert.Equal(PaceVerdict.Fast, band.Judge(211));
    }

    [Fact]
    public void ATargetPower_IsOnlyForAMachine_AndNeverBesideATargetPace()
    {
        WorkoutSegment powered = s_bike with { PowerTarget = PowerTarget.Fixed(200) };

        Assert.NotNull(powered.PowerTarget);
        Assert.Throws<ArgumentException>(() => new WorkoutSegment(new ManualActivity("Burpees", "burpee"), new RepsTarget(10)) { PowerTarget = PowerTarget.Fixed(200) });
        Assert.Throws<ArgumentException>(() => powered with { PaceTarget = PaceTarget.Fixed(TimeSpan.FromSeconds(115)) });
        Assert.Throws<ArgumentException>(() => s_bike with { PaceTarget = PaceTarget.Fixed(TimeSpan.FromSeconds(115)), PowerTarget = PowerTarget.Fixed(200) });
        Assert.Null((powered with { PowerTarget = null }).PowerTarget);
    }

    [Fact]
    public void TheShareOnPower_CountsEachStretchOfTheTraceAtItsWatts()
    {
        // Four stretches of 10 s: 200 W (on), 205 W (on), 150 W (low), 260 W (high).
        StrokeTrace trace = new([
            new TracePoint(TimeSpan.Zero, 0, 0, 80, null),
            new TracePoint(TimeSpan.FromSeconds(10), 80, 200, 80, null),
            new TracePoint(TimeSpan.FromSeconds(20), 160, 205, 80, null),
            new TracePoint(TimeSpan.FromSeconds(30), 230, 150, 75, null),
            new TracePoint(TimeSpan.FromSeconds(40), 320, 260, 90, null),
        ]);
        SegmentResult done = new SegmentResult(s_bike, DateTimeOffset.UnixEpoch, new SegmentMeasurement(Distance.FromMeters(320), TimeSpan.FromSeconds(40), 10, 80, 204, null))
        {
            Trace = trace,
            PowerBand = new PowerBand(200, 5),
        };

        Assert.Equal(0.5, done.ShareOnPower);
        Assert.Null(done.ShareOnPace);
        Assert.Null((done with { PowerBand = null }).ShareOnPower);
        Assert.Null((done with { Trace = null }).ShareOnPower);
    }

    [Fact]
    public void AWorkoutKeepsThePowerAimedAt_OnlyOnTheMachines()
    {
        WorkoutSegment burpees = new(new ManualActivity("Burpees", "burpee"), new RepsTarget(10));
        WorkoutPlan plan = new(WorkoutPlanId.New(), "Mixto", [new WorkoutBlock([s_bike, burpees], rounds: 1)], new ForTimeScoring(TransitionTiming.Included));
        DateTimeOffset at = DateTimeOffset.UnixEpoch;
        CompletedWorkout workout = new(CompletedWorkoutId.New(), plan,
        [
            new SegmentResult(s_bike, at, new SegmentMeasurement(Distance.FromMeters(2500), TimeSpan.FromMinutes(5), 50, 85, 210, null)),
            new SegmentResult(burpees, at.AddMinutes(5), SegmentMeasurement.ForManualActivity(TimeSpan.FromMinutes(1), 10)),
        ], at);
        PowerBand band = new(210, 5);

        CompletedWorkout powered = workout.Powered(_ => band);

        Assert.Equal(band, powered.Results[0].PowerBand);
        Assert.Null(powered.Results[1].PowerBand);
        Assert.Same(workout, workout.Powered(_ => null));
    }
}
