using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;

using ErgApp.App.Resources.Strings;
using ErgApp.App.Settings;
using ErgApp.Application.CompletedWorkouts;
using ErgApp.Application.HeartRate;
using ErgApp.Application.Workouts;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Workout;

/// <summary>
/// What goes with a workout besides the machines, settled before the start: an earlier run to race against (the
/// best, or the one the athlete chose) and the strap or watch the heart rate comes from when the monitor has none.
/// </summary>
public sealed partial class RunExtrasViewModel(ICompletedWorkoutRepository history, HeartRateSource heartRate, IHeartRateSettings heartRateSettings, TimeProvider timeProvider) : ObservableObject
{
    private CompletedWorkout? _chosenGhost;
    private GhostRun? _ghostOffer;

    /// <summary>An earlier run of this workout can be raced against: the best, or the one the athlete chose.</summary>
    [ObservableProperty]
    public partial bool HasGhostOffer { get; private set; }

    [ObservableProperty]
    public partial string GhostOfferText { get; private set; } = string.Empty;

    /// <summary>The athlete wants to race against it.</summary>
    [ObservableProperty]
    public partial bool UsesGhost { get; set; }

    /// <summary>The strap or watch the workout will take the heart rate from, when the monitor has none.</summary>
    [ObservableProperty]
    public partial string HeartRateStatus { get; private set; } = string.Empty;

    /// <summary>The earlier run to race against in the workout about to start, if the athlete wants one.</summary>
    public GhostRun? Ghost => UsesGhost ? _ghostOffer : null;

    /// <summary>That very run is the one to race against (ErgZone's ReRow).</summary>
    public void RaceAgainst(CompletedWorkout earlier)
    {
        ArgumentNullException.ThrowIfNull(earlier);
        _chosenGhost = earlier;
    }

    /// <summary>Another workout: nothing chosen any more.</summary>
    public void Forget()
    {
        _chosenGhost = null;
        _ghostOffer = null;
        HasGhostOffer = false;
        UsesGhost = false;
    }

    /// <summary>
    /// Before the start: the strap that will be used and the run to race against: the chosen one, or the best for the
    /// athlete's own workouts (a box's WOD or a contest is not raced against an earlier run unless one was chosen).
    /// </summary>
    public async Task PrepareAsync(WorkoutPlan? plan, bool isShared, CancellationToken cancellationToken)
    {
        HeartRateStatus = heartRateSettings.MonitorName is string monitor ? Localized.Format(AppResources.HeartRateWillUse, monitor) : string.Empty;
        if (plan is null)
        {
            HasGhostOffer = false;
            return;
        }

        _ghostOffer = _chosenGhost is CompletedWorkout chosen
            ? GhostRun.From(chosen)
            : !isShared ? GhostRun.BestFor(plan, await history.ListAsync(cancellationToken)) : null;
        HasGhostOffer = _ghostOffer is not null;
        UsesGhost = _ghostOffer is not null && _chosenGhost is not null;
        GhostOfferText = _ghostOffer is GhostRun ghost
            ? Localized.Format(
                _chosenGhost is null ? AppResources.GhostOfferBest : AppResources.GhostOfferChosen,
                ghost.Workout.StartedAt.ToLocalTime().ToString("d MMM", CultureInfo.CurrentCulture),
                ghost.Workout.Score.IsFinished ? WorkoutFormat.Time(ghost.Workout.Score.Time) : Localized.Format(AppResources.HeadlineSegments, ghost.Workout.Score.CompletedSegments))
            : string.Empty;
    }

    /// <summary>The athlete's maximum heart rate today, for the zones; none without it or a birth year.</summary>
    public int? HeartRateMaximum() => heartRateSettings.EffectiveMaximum(DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime));

    /// <summary>Connects the chosen strap (true when there is none to connect); it then keeps itself connected until the end.</summary>
    public Task<bool> ConnectStrapAsync(CancellationToken cancellationToken)
        => heartRateSettings.MonitorId is string monitorId ? heartRate.ConnectAsync(monitorId, cancellationToken) : Task.FromResult(true);

    public Task DisconnectStrapAsync() => heartRate.DisconnectAsync();
}
