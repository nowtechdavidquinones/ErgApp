using ErgApp.Application.CompletedWorkouts;
using ErgApp.Application.Workouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Tests.Workouts;

public sealed class PaceGuideTests
{
    private static readonly DateTimeOffset s_at = new(2026, 12, 2, 18, 0, 0, TimeSpan.Zero);

    private static PersonalBest Best(MachineType machine, int meters, TimeSpan time)
        => new(machine, new BenchmarkEvent(meters, TimeSpan.Zero), time, meters, s_at, CompletedWorkoutId.New());

    [Fact]
    public void The2000mPace_IsPerTheMachinesPaceDistance()
    {
        PaceGuide guide = PaceGuide.From([Best(MachineType.RowErg, 2000, TimeSpan.FromMinutes(7)), Best(MachineType.BikeErg, 2000, TimeSpan.FromSeconds(200)), Best(MachineType.SkiErg, 500, TimeSpan.FromSeconds(100))]);

        Assert.Equal(TimeSpan.FromSeconds(105), guide.Best2KPace(MachineType.RowErg));
        Assert.Equal(TimeSpan.FromSeconds(100), guide.Best2KPace(MachineType.BikeErg));
        Assert.Null(guide.Best2KPace(MachineType.SkiErg));
    }

    [Fact]
    public void EachSegment_GetsItsBand_AndOneWithoutA2000mSaysSo()
    {
        PaceGuide guide = PaceGuide.From([Best(MachineType.RowErg, 2000, TimeSpan.FromMinutes(7))]);
        WorkoutSegment rowFrom2K = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500))) { PaceTarget = PaceTarget.FromBest2K(TimeSpan.FromSeconds(5)) };
        WorkoutSegment skiFrom2K = new(MachineType.SkiErg, new DistanceTarget(Distance.FromMeters(500))) { PaceTarget = PaceTarget.FromBest2K(TimeSpan.FromSeconds(5)) };
        WorkoutSegment skiFixed = skiFrom2K with { PaceTarget = PaceTarget.Fixed(TimeSpan.FromSeconds(120)) };
        WorkoutSegment plain = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500)));

        Assert.Equal(new PaceBand(TimeSpan.FromSeconds(110), PaceTarget.DefaultMargin), guide.BandFor(rowFrom2K));
        Assert.Null(guide.BandFor(skiFrom2K));
        Assert.True(guide.LacksBest2K(skiFrom2K));
        Assert.False(guide.LacksBest2K(rowFrom2K));
        Assert.Equal(TimeSpan.FromSeconds(120), guide.BandFor(skiFixed)!.Target);
        Assert.Null(guide.BandFor(plain));
    }

    [Fact]
    public void EachSegment_GetsItsPowerBand_FromTheFtpOfItsMachine_AndOneWithoutAnFtpSaysSo()
    {
        PaceGuide guide = PaceGuide.None.WithFtps(new Dictionary<MachineType, int> { [MachineType.BikeErg] = 240, [MachineType.RowErg] = 5 });
        WorkoutSegment bikeFromFtp = new(MachineType.BikeErg, new TimeTarget(TimeSpan.FromMinutes(5))) { PowerTarget = PowerTarget.FromFtp(75) };
        WorkoutSegment rowFromFtp = new(MachineType.RowErg, new TimeTarget(TimeSpan.FromMinutes(5))) { PowerTarget = PowerTarget.FromFtp(75) };
        WorkoutSegment rowWatts = rowFromFtp with { PowerTarget = PowerTarget.Fixed(180, 10) };

        Assert.Equal(new PowerBand(180, PowerTarget.DefaultMarginPercent), guide.PowerBandFor(bikeFromFtp));
        Assert.Equal(240, guide.Ftp(MachineType.BikeErg));
        Assert.Null(guide.Ftp(MachineType.RowErg));
        Assert.Null(guide.PowerBandFor(rowFromFtp));
        Assert.True(guide.LacksFtp(rowFromFtp));
        Assert.False(guide.LacksFtp(bikeFromFtp));
        Assert.False(guide.LacksFtp(rowWatts));
        Assert.Equal(new PowerBand(180, 10), guide.PowerBandFor(rowWatts));
        Assert.Null(guide.BandFor(rowWatts));
        Assert.Null(PaceGuide.None.PowerBandFor(bikeFromFtp));
    }

    [Fact]
    public void OffPower_IsToldOnceAfterFiveSeconds_NeverWhileGettingGoing()
    {
        PowerWatch watch = new(new PowerBand(200, 5));

        bool atStart = watch.Observe(TimeSpan.FromSeconds(5), 150).Tell;
        (PaceVerdict verdict, bool tooSoon) = watch.Observe(TimeSpan.FromSeconds(12), 150);
        bool told = watch.Observe(TimeSpan.FromSeconds(17), 150).Tell;
        PaceVerdict back = watch.Observe(TimeSpan.FromSeconds(18), 205).Verdict;

        Assert.False(atStart);
        Assert.Equal((PaceVerdict.Slow, false), (verdict, tooSoon));
        Assert.True(told);
        Assert.Equal(PaceVerdict.OnPace, back);
    }

    [Fact]
    public void OffPace_IsToldOnceAfterFiveSeconds_NeverWhileGettingGoing()
    {
        PaceWatch watch = new(new PaceBand(TimeSpan.FromSeconds(115), TimeSpan.FromSeconds(2)));
        TimeSpan slow = TimeSpan.FromSeconds(125), onPace = TimeSpan.FromSeconds(115);

        bool atStart = watch.Observe(TimeSpan.FromSeconds(2), slow).Tell || watch.Observe(TimeSpan.FromSeconds(9), slow).Tell;
        (PaceVerdict verdict, bool tooSoon) = watch.Observe(TimeSpan.FromSeconds(12), slow);
        bool told = watch.Observe(TimeSpan.FromSeconds(17), slow).Tell;
        bool again = watch.Observe(TimeSpan.FromSeconds(25), slow).Tell;
        bool back = watch.Observe(TimeSpan.FromSeconds(26), onPace).Tell;
        bool fastAfter = watch.Observe(TimeSpan.FromSeconds(27), TimeSpan.FromSeconds(100)).Tell || watch.Observe(TimeSpan.FromSeconds(32), TimeSpan.FromSeconds(100)).Tell;

        Assert.False(atStart);
        Assert.Equal((PaceVerdict.Slow, false), (verdict, tooSoon));
        Assert.True(told);
        Assert.False(again);
        Assert.False(back);
        Assert.True(fastAfter);
    }
}
