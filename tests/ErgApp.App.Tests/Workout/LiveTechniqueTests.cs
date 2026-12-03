using ErgApp.App.Resources.Strings;
using ErgApp.App.Tests.Fakes;
using ErgApp.App.Workout;
using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Tests.Workout;

public sealed class LiveTechniqueTests
{
    private static readonly int[] s_pull = [4, 40, 110, 170, 190, 160, 110, 60, 20, 3];

    public LiveTechniqueTests() => TestCulture.Use();

    [Fact]
    public void TheTechniquePage_IsAnOption_AndShowsTheLastPullAndTheRhythm_OnceTheMonitorSendsThem()
    {
        LiveWorkoutViewModel live = new();
        WorkoutSegment row = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500)));
        live.Start(new WorkoutPlan(WorkoutPlanId.New(), "500 m", [new WorkoutBlock([row], rounds: 1)], new ForTimeScoring(TransitionTiming.Included)));
        bool before = live.HasStroke || live.HasStrokeCurve;
        StrokeMetrics stroke = new(1.42, 520, 900) { DriveTime = TimeSpan.FromSeconds(0.8), RecoveryTime = TimeSpan.FromSeconds(1.68) };

        live.ShowSample(new ErgLiveSample(MachineType.RowErg, "PM5", new ErgSample(TimeSpan.FromSeconds(20), Distance.FromMeters(80), 26, 250, null) { Stroke = stroke, ForceCurve = ForceCurve.TryFrom(s_pull) }));

        Assert.False(before);
        Assert.True(live.IsCardView);
        Assert.True(live.HasStroke && live.HasStrokeCurve);
        Assert.Equal(Localized.Format(AppResources.StrokeRhythmValue, "0.80", "1.68", "2.1"), live.StrokeRhythm);
        live.IsTechniqueView = true;
        Assert.False(live.IsCardView);
    }
}
