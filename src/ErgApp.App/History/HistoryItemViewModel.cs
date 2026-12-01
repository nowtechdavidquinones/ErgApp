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
    public HistoryItemViewModel(CompletedWorkout workout, IFileSystem fileSystem, string uploadText = "")
    {
        UploadText = uploadText;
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
}
