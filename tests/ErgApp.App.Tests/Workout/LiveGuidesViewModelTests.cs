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
}
