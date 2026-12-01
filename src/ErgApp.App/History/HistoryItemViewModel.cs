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

    public HistoryItemViewModel(CompletedWorkout workout, IFileSystem fileSystem, string uploadText = "", IHistoryActions? actions = null)
    {
        UploadText = uploadText;
        _actions = actions;
        WodTitle = workout?.Wod is { } wod ? Localized.Format(AppResources.HistoryForWod, wod.Title)
            : workout?.Contest is { } contest ? Localized.Format(AppResources.HistoryForContest, contest.Title)
            : string.Empty;
        ArgumentNullException.ThrowIfNull(workout);
        PhotoPath = workout.PhotoFileName is string photo ? ManualResultViewModel.PhotoPathOf(fileSystem, photo) : null;
        Workout = workout;
        Summary.Show(workout);
        Date = workout.StartedAt.ToLocalTime().ToString(AppResources.DateFormat, CultureInfo.CurrentCulture);
        Machines = string.Join(", ", workout.Plan.RequiredMachines);
    }

    public CompletedWorkout Workout { get; }

    /// <summary>Where it stands with the server (sent, waiting, refused and why); empty without an account.</summary>
    public string UploadText { get; }

    public bool HasUploadText => UploadText.Length > 0;

    /// <summary>The box's WOD it was done for, if any.</summary>
    public string WodTitle { get; }

    public bool IsForWod => WodTitle.Length > 0;

    /// <summary>Repeat and save-as-mine are offered where the list can do them (the history, not the home card).</summary>
    public bool HasActions => _actions is not null && !Workout.IsManualEntry;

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
    private Task SameWorkoutAsync() => _actions?.OpenSameAsync(Workout) ?? Task.CompletedTask;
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

    /// <summary>Every time this same workout was done, compared.</summary>
    Task OpenSameAsync(CompletedWorkout workout);
}
