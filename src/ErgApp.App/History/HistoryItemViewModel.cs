using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.ManualEntry;
using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout;
using ErgApp.Domain.Results;

namespace ErgApp.App.History;

public sealed partial class HistoryItemViewModel : ObservableObject
{
    private readonly IHistoryActions? _actions;

    public HistoryItemViewModel(CompletedWorkout workout, IFileSystem fileSystem, string uploadText = "", IHistoryActions? actions = null, int? maximumHeartRate = null)
    {
        UploadText = uploadText;
        _actions = actions;
        WodTitle = workout?.Wod is { } wod ? Localized.Format(AppResources.HistoryForWod, wod.Title)
            : workout?.Contest is { } contest ? Localized.Format(AppResources.HistoryForContest, contest.Title)
            : string.Empty;
        ArgumentNullException.ThrowIfNull(workout);
        PhotoPath = workout.PhotoFileName is string photo ? ManualResultViewModel.PhotoPathOf(fileSystem, photo) : null;
        Workout = workout;
        CanHide = actions is not null;
        Summary.Show(workout, maximumHeartRate);
        Date = workout.StartedAt.ToLocalTime().ToString(AppResources.DateFormat, CultureInfo.CurrentCulture);
        Machines = string.Join(", ", workout.Plan.RequiredMachines);
    }

    /// <summary>The workout; it changes when the athlete hides it from the rankings or shows it again.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Flags), nameof(HasFlags), nameof(HideText))]
    public partial CompletedWorkout Workout { get; private set; }

    /// <summary>Scaled, hidden from the rankings, or both; empty for neither.</summary>
    public string Flags => string.Join(" · ", new[]
    {
        Workout.IsScaled ? AppResources.HistoryScaledTag : null,
        Workout.IsHidden ? AppResources.HistoryHiddenTag : null,
    }.OfType<string>());

    public bool HasFlags => Workout.IsScaled || Workout.IsHidden;

    /// <summary>Hiding it from the rankings is offered in the history, not on the home card.</summary>
    public bool CanHide { get; }

    public string HideText => Workout.IsHidden ? AppResources.HistoryShow : AppResources.HistoryHide;

    /// <summary>Where it stands with the server (sent, waiting, refused and why); empty without an account.</summary>
    public string UploadText { get; }

    public bool HasUploadText => UploadText.Length > 0;

    /// <summary>The box's WOD it was done for, if any.</summary>
    public string WodTitle { get; }

    public bool IsForWod => WodTitle.Length > 0;

    /// <summary>Repeat and save-as-mine are offered where the list can do them (the history, not the home card).</summary>
    public bool HasActions => _actions is not null && !Workout.IsManualEntry;

    /// <summary>Sharing it by link: only a workout of the athlete's own, never one done for a WOD or a contest.</summary>
    public bool CanShareWorkout => HasActions && Application.Cloud.WorkoutSharing.CanShare(Workout.Plan, Workout);

    public WorkoutSummaryViewModel Summary { get; } = new();

    public string Date { get; }

    public string Machines { get; }

    public bool IsManualEntry => Workout.IsManualEntry;

    public string? PhotoPath { get; }

    public bool HasPhoto => PhotoPath is not null;

    [ObservableProperty]
    public partial bool IsExpanded { get; private set; }

    [RelayCommand]
    private void Toggle() => IsExpanded = !IsExpanded;

    [RelayCommand]
    private Task RepeatAsync() => _actions?.RepeatAsync(Workout) ?? Task.CompletedTask;

    [RelayCommand]
    private Task SaveAsMineAsync() => _actions?.SaveAsMineAsync(Workout) ?? Task.CompletedTask;

    [RelayCommand]
    private Task ShareAsync() => _actions?.ShareAsync(Workout) ?? Task.CompletedTask;

    [RelayCommand]
    private Task ShareWorkoutAsync() => _actions?.ShareWorkoutAsync(Workout) ?? Task.CompletedTask;

    [RelayCommand]
    private Task SameWorkoutAsync() => _actions?.OpenSameAsync(Workout) ?? Task.CompletedTask;

    /// <summary>The less common things to do with it, in a list: keep its plan, compare it, share the workout, hide it.</summary>
    [RelayCommand]
    private async Task MoreAsync()
    {
        if (_actions is null)
        {
            return;
        }

        List<string> choices = [];
        if (HasActions)
        {
            choices.Add(AppResources.HistorySaveAsMine);
            choices.Add(AppResources.SameWorkoutOpen);
        }

        if (CanShareWorkout)
        {
            choices.Add(AppResources.ShareWorkout);
        }

        if (CanHide)
        {
            choices.Add(HideText);
        }

        if (HasActions && _actions.CanSendToLogbook)
        {
            choices.Add(AppResources.LogbookSend);
        }

        string? chosen = await _actions.ChooseAsync(choices);
        if (chosen == AppResources.HistorySaveAsMine)
        {
            await SaveAsMineAsync();
        }
        else if (chosen == AppResources.SameWorkoutOpen)
        {
            await SameWorkoutAsync();
        }
        else if (chosen == AppResources.ShareWorkout)
        {
            await ShareWorkoutAsync();
        }
        else if (chosen == HideText)
        {
            await HideAsync();
        }
        else if (chosen == AppResources.LogbookSend)
        {
            await _actions.SendToLogbookAsync(Workout);
        }
    }

    [RelayCommand]
    private async Task HideAsync()
    {
        if (_actions is not null)
        {
            Workout = await _actions.SetHiddenAsync(Workout, !Workout.IsHidden);
        }
    }
}

/// <summary>What can be done again with a finished workout.</summary>
public interface IHistoryActions
{
    /// <summary>
    /// The same workout again, straight to the machines. If it was a WOD that is still open, it is done for the WOD
    /// again (its rule for attempts says whether it counts); if not, as the athlete's own.
    /// </summary>
    Task RepeatAsync(CompletedWorkout workout);

    /// <summary>A copy of its plan in My workouts, the athlete's to change.</summary>
    Task SaveAsMineAsync(CompletedWorkout workout);

    /// <summary>The result as an image card to share outside the app.</summary>
    Task ShareAsync(CompletedWorkout workout);

    /// <summary>Signed in: a workout can be sent to the athlete's Concept2 Logbook by hand.</summary>
    bool CanSendToLogbook => false;

    /// <summary>Sends it to the Logbook (the server says whether it can go) and says how it went.</summary>
    Task SendToLogbookAsync(CompletedWorkout workout) => Task.CompletedTask;

    /// <summary>One of a few things to do, or null when the person cancels.</summary>
    Task<string?> ChooseAsync(IReadOnlyList<string> choices);

    /// <summary>The workout itself by link, for friends to do it too and appear in its ranking.</summary>
    Task ShareWorkoutAsync(CompletedWorkout workout);

    /// <summary>Every time this same workout was done, compared.</summary>
    Task OpenSameAsync(CompletedWorkout workout);

    /// <summary>Keeps it out of every ranking, or shows it again; the change goes up with the next sync.</summary>
    Task<CompletedWorkout> SetHiddenAsync(CompletedWorkout workout, bool hidden);
}
