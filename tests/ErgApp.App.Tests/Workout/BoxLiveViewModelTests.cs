using ErgApp.App.Resources.Strings;
using ErgApp.App.Tests.Fakes;
using ErgApp.App.Workout;
using ErgApp.Application.Cloud;

namespace ErgApp.App.Tests.Workout;

public sealed class BoxLiveViewModelTests
{
    private static readonly DateTimeOffset s_phoneNow = new(2026, 12, 3, 18, 0, 0, TimeSpan.Zero);

    public BoxLiveViewModelTests() => TestCulture.Use();

    [Fact]
    public void WhenTheCoachPrepares_ThePhoneSaysReady_AndTheirCountdownComesOnThePhonesClock()
    {
        BoxLiveViewModel box = Joined();

        BoxLiveStep preparing = box.Show(Reply(CloudLivePhase.Preparing), s_phoneNow, hasStarted: false);
        string preparingText = box.Banner;
        // The server's clock is 2 s ahead of the phone's: its start in 10 s is in 8 s on the phone.
        BoxLiveStep countdown = box.Show(Reply(CloudLivePhase.Countdown, startsAt: s_phoneNow.AddSeconds(12), serverNow: s_phoneNow.AddSeconds(2)), s_phoneNow, hasStarted: false);
        BoxLiveStep again = box.Show(Reply(CloudLivePhase.Countdown, startsAt: s_phoneNow.AddSeconds(12), serverNow: s_phoneNow.AddSeconds(3)), s_phoneNow.AddSeconds(1), hasStarted: false);

        Assert.True(preparing.SendReady);
        Assert.True(preparing.CancelCountdown);
        Assert.Equal(AppResources.LiveBannerPreparing, preparingText);
        Assert.Equal(s_phoneNow.AddSeconds(10), countdown.CountdownTo);
        Assert.Null(again.CountdownTo);
        Assert.Equal(AppResources.LiveBannerCountdown, box.Banner);
    }

    [Fact]
    public void ReadyIsOnlySaid_OnceTheMachineIsSetUp_AndTakenBackIfItStopsBeingSo()
    {
        BoxLiveViewModel box = Joined();

        BoxLiveStep connecting = box.Show(Reply(CloudLivePhase.Preparing), s_phoneNow, hasStarted: false, machinesReady: false);
        string connectingText = box.Banner;
        BoxLiveStep lost = box.Show(new CloudLiveReply(State(CloudLiveMode.Together, CloudLivePhase.Preparing) with { Ready = true }, CloudLiveProblem.None), s_phoneNow, hasStarted: false, machinesReady: false);

        BoxLiveStep alreadyReady = box.Show(new CloudLiveReply(State(CloudLiveMode.Together, CloudLivePhase.Preparing) with { Ready = true }, CloudLiveProblem.None), s_phoneNow, hasStarted: false);

        Assert.Null(connecting.SendReady);
        Assert.Equal(AppResources.LiveBannerConnecting, connectingText);
        Assert.False(lost.SendReady);
        Assert.Null(alreadyReady.SendReady);
        Assert.Equal(AppResources.LiveBannerReady, box.Banner);
    }

    [Fact]
    public void AFalseStart_IsAWarning_AndAStartPreparedAgainOnceOff_MeansStartingAgain()
    {
        BoxLiveViewModel box = Joined();

        box.Show(Reply(CloudLivePhase.Countdown, startsAt: s_phoneNow.AddSeconds(5), falseStart: true), s_phoneNow, hasStarted: true);
        bool warned = box.IsAlert && box.Banner == AppResources.LiveBannerFalseStart;
        BoxLiveStep repeated = box.Show(Reply(CloudLivePhase.Preparing), s_phoneNow.AddSeconds(20), hasStarted: true);

        Assert.True(warned);
        Assert.True(repeated.Restart);
        Assert.Null(repeated.SendReady);
    }

    [Fact]
    public void ByHeats_OutOfTurn_ItSaysWhichHeatIsTheirs_AndWithoutNetworkOrSession_TheWorkoutGoesOn()
    {
        BoxLiveViewModel box = Joined();

        box.Show(Reply(CloudLivePhase.Racing, myTurn: false, heat: 3, currentHeat: 1), s_phoneNow, hasStarted: false);
        string outOfTurn = box.Banner;
        BoxLiveStep offline = box.Show(new CloudLiveReply(null, CloudLiveProblem.Unreachable), s_phoneNow, hasStarted: true);
        string offlineText = box.Banner;
        box.Show(new CloudLiveReply(null, CloudLiveProblem.Gone), s_phoneNow, hasStarted: true);

        Assert.Equal(Localized.Format(AppResources.LiveBannerYourHeat, 3, 1), outOfTurn);
        Assert.Equal(BoxLiveStep.Nothing, offline);
        Assert.Equal(AppResources.LiveBannerOffline, offlineText);
        Assert.Equal(AppResources.LiveBannerGone, box.Banner);
        Assert.False(box.IsAlert);
    }

    [Fact]
    public void AFreeSession_NeverWaitsForTheCoach()
    {
        BoxLiveViewModel box = new();
        box.Join(State(CloudLiveMode.Free, CloudLivePhase.Waiting));

        BoxLiveStep step = box.Show(new CloudLiveReply(State(CloudLiveMode.Free, CloudLivePhase.Waiting), CloudLiveProblem.None), s_phoneNow, hasStarted: true);

        Assert.False(box.WaitsForCoach);
        Assert.Equal(BoxLiveStep.Nothing, step);
        Assert.Equal(AppResources.LiveBannerFree, box.Banner);
    }

    private static BoxLiveViewModel Joined()
    {
        BoxLiveViewModel box = new();
        box.Join(State(CloudLiveMode.Together, CloudLivePhase.Waiting));
        Assert.True(box.WaitsForCoach);
        Assert.Equal(AppResources.LiveBannerWaiting, box.Banner);
        return box;
    }

    private static CloudLiveReply Reply(CloudLivePhase phase, DateTimeOffset? startsAt = null, DateTimeOffset? serverNow = null, bool falseStart = false, bool myTurn = true, int heat = 1, int currentHeat = 1)
        => new(State(CloudLiveMode.Together, phase) with { StartsAt = startsAt, ServerNow = serverNow ?? s_phoneNow, FalseStart = falseStart, MyTurn = myTurn, Heat = heat, CurrentHeat = currentHeat }, CloudLiveProblem.None);

    private static CloudLiveState State(CloudLiveMode mode, CloudLivePhase phase)
        => new(Guid.Empty, Guid.Empty, mode, phase, s_phoneNow, null, 1, 1, true, false, false);
}
