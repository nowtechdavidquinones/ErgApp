using CommunityToolkit.Mvvm.ComponentModel;

using ErgApp.App.Resources.Strings;
using ErgApp.Application.Cloud;

namespace ErgApp.App.Workout;

/// <summary>
/// The box's live session while the athlete trains: a line on the live screen that says where the start is, and what
/// the phone does with each answer from the server (say «ready», count down with the coach, start again after a false
/// start). The workout never waits for it: without network it goes on and its result uploads later.
/// </summary>
public sealed partial class BoxLiveViewModel : ObservableObject
{
    private DateTimeOffset? _countdownTo;

    public BoxLiveViewModel()
    {
        Banner = string.Empty;
    }

    /// <summary>The live session the athlete joined for this WOD; none for their own workouts.</summary>
    public CloudLiveState? Joined { get; private set; }

    public bool IsJoined => Joined is not null;

    /// <summary>The coach gives the start (together or by heats): the phone waits for their countdown.</summary>
    public bool WaitsForCoach => Joined?.HasCoachStart == true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBanner))]
    public partial string Banner { get; private set; }

    public bool HasBanner => Banner.Length > 0;

    /// <summary>The line is a warning (a false start), not news.</summary>
    [ObservableProperty]
    public partial bool IsAlert { get; private set; }

    public void Join(CloudLiveState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        Joined = state;
        _countdownTo = null;
        IsAlert = false;
        Banner = state.HasCoachStart ? AppResources.LiveBannerWaiting : AppResources.LiveBannerFree;
        OnPropertyChanged(nameof(IsJoined));
        OnPropertyChanged(nameof(WaitsForCoach));
    }

    public void Forget()
    {
        Joined = null;
        _countdownTo = null;
        IsAlert = false;
        Banner = string.Empty;
        OnPropertyChanged(nameof(IsJoined));
        OnPropertyChanged(nameof(WaitsForCoach));
    }

    /// <summary>A new run of the same WOD: the countdown seen before no longer counts.</summary>
    public void BeginRun()
    {
        _countdownTo = null;
        IsAlert = false;
    }

    /// <summary>
    /// What an answer from the server means for the phone. The countdown comes on the server's clock and is turned
    /// into the phone's; a start prepared again once the athlete set off means the coach is repeating it. «Ready» is
    /// only said once the machine of the first piece is connected and its monitor set up (or it starts off the
    /// machines), and taken back if it stops being so.
    /// </summary>
    public BoxLiveStep Show(CloudLiveReply reply, DateTimeOffset phoneNow, bool hasStarted, bool machinesReady = true)
    {
        ArgumentNullException.ThrowIfNull(reply);
        if (Joined is null)
        {
            return BoxLiveStep.Nothing;
        }

        switch (reply.Problem)
        {
            case CloudLiveProblem.Unreachable:
                Say(AppResources.LiveBannerOffline, alert: false);
                return BoxLiveStep.Nothing;
            case CloudLiveProblem.Gone:
                Say(AppResources.LiveBannerGone, alert: false);
                return BoxLiveStep.Nothing;
            case CloudLiveProblem.NotJoined:
                Say(AppResources.LiveBannerLeft, alert: false);
                return BoxLiveStep.Nothing;
        }

        if (reply.State is not CloudLiveState state)
        {
            return BoxLiveStep.Nothing;
        }

        Joined = state;
        if (state.Phase == CloudLivePhase.Closed)
        {
            Say(AppResources.LiveBannerGone, alert: false);
            return BoxLiveStep.Nothing;
        }

        if (!state.HasCoachStart)
        {
            Say(AppResources.LiveBannerFree, alert: false);
            return BoxLiveStep.Nothing;
        }

        if (!state.MyTurn && state.Phase != CloudLivePhase.HeatDone)
        {
            Say(state.Heat > state.CurrentHeat ? Localized.Format(AppResources.LiveBannerYourHeat, state.Heat, state.CurrentHeat) : AppResources.LiveBannerWaiting, alert: false);
            return BoxLiveStep.Nothing;
        }

        switch (state.Phase)
        {
            case CloudLivePhase.Preparing when hasStarted:
                Say(AppResources.LiveBannerRestart, alert: true);
                return BoxLiveStep.Nothing with { Restart = true };
            case CloudLivePhase.Preparing:
                _countdownTo = null;
                Say(!machinesReady ? AppResources.LiveBannerConnecting : state.Ready ? AppResources.LiveBannerReady : AppResources.LiveBannerPreparing, alert: false);
                return BoxLiveStep.Nothing with { SendReady = state.Ready == machinesReady ? null : machinesReady, CancelCountdown = true };
            case CloudLivePhase.Countdown or CloudLivePhase.Racing when state.FalseStart:
                Say(AppResources.LiveBannerFalseStart, alert: true);
                return CountdownStep(state, phoneNow);
            case CloudLivePhase.Countdown:
                Say(AppResources.LiveBannerCountdown, alert: false);
                return CountdownStep(state, phoneNow);
            case CloudLivePhase.Racing:
                Say(AppResources.LiveBannerRacing, alert: false);
                return CountdownStep(state, phoneNow);
            case CloudLivePhase.HeatDone:
                Say(AppResources.LiveBannerHeatDone, alert: false);
                return BoxLiveStep.Nothing;
            default:
                Say(AppResources.LiveBannerWaiting, alert: false);
                return BoxLiveStep.Nothing with { CancelCountdown = _countdownTo is not null && !hasStarted };
        }
    }

    /// <summary>The coach's start as the phone's clock sees it, said once per start.</summary>
    private BoxLiveStep CountdownStep(CloudLiveState state, DateTimeOffset phoneNow)
    {
        if (state.StartsAt is not DateTimeOffset startsAt)
        {
            return BoxLiveStep.Nothing;
        }

        DateTimeOffset onPhone = startsAt - (state.ServerNow - phoneNow);
        if (_countdownTo is DateTimeOffset seen && Math.Abs((seen - onPhone).TotalMilliseconds) < 500)
        {
            return BoxLiveStep.Nothing;
        }

        _countdownTo = onPhone;
        return BoxLiveStep.Nothing with { CountdownTo = onPhone };
    }

    private void Say(string text, bool alert)
    {
        Banner = text;
        IsAlert = alert;
    }
}

/// <summary>What the phone does after an answer from the live session; <see cref="SendReady"/> is «ready» to say, or to take back.</summary>
public sealed record BoxLiveStep(bool? SendReady, DateTimeOffset? CountdownTo, bool CancelCountdown, bool Restart)
{
    public static BoxLiveStep Nothing { get; } = new(null, null, false, false);
}
