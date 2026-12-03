using ErgApp.App.Resources.Strings;
using ErgApp.App.Tests.Fakes;
using ErgApp.App.Workout;
using ErgApp.Application.Ergs;
using ErgApp.Application.Workouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Tests.Workout;

public sealed class LiveGuidesViewModelTests
{
    private static readonly Distance s_per500 = MachineType.RowErg.PaceReferenceDistance();

    public LiveGuidesViewModelTests() => TestCulture.Use();

    private static ErgSample Sample(int seconds, int meters, int rate = 26, int? heartRate = null)
        => new(TimeSpan.FromSeconds(seconds), Distance.FromMeters(meters), rate, 200, heartRate);

    [Fact]
    public void TheGhost_SaysHowManyMetresAndSecondsTheAthleteIsAhead()
    {
        WorkoutPlan plan = Workouts.Row2K();
        LiveGuidesViewModel guides = new();
        guides.UseGhost(GhostRun.From(Workouts.Done(plan, 420, Workouts.Trace)));
        guides.Begin(plan.SegmentAt(1));
        Assert.True(guides.HasGhost);

        guides.Show(Sample(15, 80), s_per500);

        Assert.True(guides.IsAheadOfGhost);
        Assert.False(guides.IsBehindGhost);
        Assert.Contains("10 m · 1.7 s", guides.GhostText, StringComparison.Ordinal);
    }

    [Fact]
    public void TheGhost_SaysHowFarBehindTheAthleteIs()
    {
        WorkoutPlan plan = Workouts.Row2K();
        LiveGuidesViewModel guides = new();
        guides.UseGhost(GhostRun.From(Workouts.Done(plan, 420, Workouts.Trace)));
        guides.Begin(plan.SegmentAt(1));

        guides.Show(Sample(15, 55), s_per500);

        Assert.True(guides.IsBehindGhost);
        Assert.Contains("15 m", guides.GhostText, StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutAGhost_NothingIsShown()
    {
        WorkoutPlan plan = Workouts.Row2K();
        LiveGuidesViewModel guides = new();
        guides.Begin(plan.SegmentAt(1));

        guides.Show(Sample(15, 80), s_per500);

        Assert.False(guides.HasGhost);
        Assert.Empty(guides.GhostText);
    }

    [Fact]
    public void TheHeartRateZone_IsShownAgainstTheMaximum()
    {
        LiveGuidesViewModel guides = new();
        guides.UseHeartRateMaximum(200);
        guides.Begin(Workouts.Row2K().SegmentAt(1));

        guides.Show(Sample(30, 120, heartRate: 170), s_per500);
        Assert.Equal("Z4 · 85%", guides.HeartRateZoneText);

        guides.Show(Sample(31, 124), s_per500);
        Assert.Empty(guides.HeartRateZoneText);
    }

    [Fact]
    public void ACadenceOffTarget_ShowsAtOnce_AndBuzzesOnceAfterAFewSeconds()
    {
        LiveGuidesViewModel guides = new();
        int buzzes = 0;
        guides.OffTarget += (_, _) => buzzes++;
        guides.Begin(Workouts.Row2K(targetRate: 24).SegmentAt(1));

        guides.Show(Sample(12, 50, rate: 30), s_per500);
        Assert.True(guides.IsRateOff);
        Assert.Equal(0, buzzes);

        guides.Show(Sample(17, 70, rate: 30), s_per500);
        guides.Show(Sample(18, 74, rate: 30), s_per500);
        Assert.Equal(1, buzzes);

        guides.Show(Sample(19, 78, rate: 25), s_per500);
        Assert.False(guides.IsRateOff);
    }

    [Fact]
    public void NoSegment_ClearsEverything()
    {
        WorkoutPlan plan = Workouts.Row2K(targetRate: 24);
        LiveGuidesViewModel guides = new();
        guides.UseGhost(GhostRun.From(Workouts.Done(plan, 420, Workouts.Trace)));
        guides.UseHeartRateMaximum(190);
        guides.Begin(plan.SegmentAt(1));
        guides.Show(Sample(15, 80, rate: 30, heartRate: 160), s_per500);

        guides.Begin(null);

        Assert.False(guides.HasGhost);
        Assert.False(guides.IsRateOff);
        Assert.False(guides.HasPaceTarget);
        Assert.Empty(guides.HeartRateZoneText);
    }

    private static PlannedSegment Bike(PowerTarget power)
    {
        WorkoutSegment bike = new(MachineType.BikeErg, new TimeTarget(TimeSpan.FromMinutes(5))) { PowerTarget = power };
        return new WorkoutPlan(WorkoutPlanId.New(), "Bici", [new WorkoutBlock([bike], rounds: 1)], new ForTimeScoring(TransitionTiming.Included)).SegmentAt(1)!;
    }

    private static ErgSample Watts(int seconds, int watts) => new(TimeSpan.FromSeconds(seconds), Distance.FromMeters(seconds * 8), 80, watts, null);

    [Fact]
    public void ATargetPower_ShowsItsBand_AndWhetherTheWattsAreInIt()
    {
        LiveGuidesViewModel guides = new();
        guides.UsePaceGuide(PaceGuide.None);
        guides.Begin(Bike(PowerTarget.Fixed(200)));
        string before = guides.PaceTargetText;

        guides.Show(Watts(15, 150), MachineType.BikeErg.PaceReferenceDistance());
        (bool slow, string low) = (guides.IsSlow, guides.PaceTargetText);
        guides.Show(Watts(16, 205), MachineType.BikeErg.PaceReferenceDistance());

        Assert.True(guides.HasPaceTarget);
        Assert.Equal("Target 190–210 W", before);
        Assert.True(slow);
        Assert.Equal("Target 190–210 W · low -50 W", low);
        Assert.True(guides.IsOnPace);
        Assert.Equal("Target 190–210 W · on target", guides.PaceTargetText);
    }

    [Fact]
    public void AShareOfTheFtp_TakesTheFtpOfThatMachine_AndWithoutOneSaysWhereToSetIt()
    {
        LiveGuidesViewModel guides = new();
        guides.UsePaceGuide(PaceGuide.None);
        guides.Begin(Bike(PowerTarget.FromFtp(85)));
        (bool withoutTarget, string hint) = (guides.HasPaceTarget, guides.PaceHint);

        guides.UsePaceGuide(PaceGuide.None.WithFtps(new Dictionary<MachineType, int> { [MachineType.BikeErg] = 250 }));
        guides.Begin(Bike(PowerTarget.FromFtp(85)));

        Assert.False(withoutTarget);
        Assert.Equal(AppResources.PowerNoFtp, hint);
        Assert.True(guides.HasPaceTarget);
        Assert.False(guides.HasPaceHint);
        Assert.Equal("Target 202–224 W", guides.PaceTargetText);
    }
}
