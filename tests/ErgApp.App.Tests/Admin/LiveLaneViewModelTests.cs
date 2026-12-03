using ErgApp.App.Admin;
using ErgApp.App.Resources.Strings;
using ErgApp.App.Tests.Fakes;
using ErgApp.Application.Cloud;

namespace ErgApp.App.Tests.Admin;

public sealed class LiveLaneViewModelTests
{
    public LiveLaneViewModelTests() => TestCulture.Use();

    [Fact]
    public void BeforeTheStart_TheCoachSeesWhoIsReady_AndCanMoveThemToAnotherHeat()
    {
        LiveLaneViewModel ready = Lane(Athlete() with { Ready = true }, CloudLivePhase.Preparing, canMove: true);
        LiveLaneViewModel notYet = Lane(Athlete() with { Signal = false }, CloudLivePhase.Preparing, canMove: true);
        LiveLaneViewModel connecting = Lane(Athlete(), CloudLivePhase.Preparing, canMove: true);

        Assert.Equal($"✓ {AppResources.LiveControlReady}", ready.Detail);
        Assert.Equal(AppResources.LiveControlNotReady, notYet.Detail);
        Assert.Equal(AppResources.LiveControlConnecting, connecting.Detail);
        Assert.True(ready.CanMove);
        Assert.Equal(("3", string.Empty), (ready.LaneText, ready.PositionText));
    }

    [Fact]
    public void DuringTheRace_ItShowsThePlaceAndNumbers_InRedForAFalseStart_AndNobodyMovesThen()
    {
        LiveLaneViewModel racing = Lane(Athlete() with { Started = true, Position = 2, Meters = 1250, PaceMs = 105_000, FalseStart = true, Signal = false }, CloudLivePhase.Racing, canMove: true);

        Assert.Equal("2", racing.PositionText);
        Assert.True(racing.IsWarning);
        Assert.False(racing.CanMove);
        Assert.StartsWith(AppResources.LiveControlFalseStart, racing.Detail, StringComparison.Ordinal);
        Assert.Contains("1,250 m", racing.Detail, StringComparison.Ordinal);
        Assert.EndsWith(AppResources.LiveControlNoSignal, racing.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void AtAStation_ItSaysWhichOne_AndAtTheFinish_TheTime()
    {
        LiveLaneViewModel station = Lane(Athlete() with { Started = true, Machine = null, Station = "Burpees · 10 reps" }, CloudLivePhase.Racing, canMove: false);
        LiveLaneViewModel finished = Lane(Athlete() with { Started = true, Finished = true, ElapsedMs = 402_000 }, CloudLivePhase.HeatDone, canMove: false);

        Assert.Equal("Burpees · 10 reps", station.Detail);
        Assert.Equal(Localized.Format(AppResources.LiveControlFinished, "6:42.0"), finished.Detail);
    }

    private static LiveLaneViewModel Lane(CloudLiveAthlete athlete, CloudLivePhase phase, bool canMove)
        => new(athlete, phase, canMove, _ => Task.CompletedTask, _ => Task.CompletedTask);

    private static CloudLiveAthlete Athlete()
        => new(Guid.NewGuid(), "La Rayo", 1, 3, 0, false, true, false, false, false, false, "row", null, 0, 0, 0, null, null, 0);
}
