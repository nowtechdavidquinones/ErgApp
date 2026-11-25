using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout;
using ErgApp.Domain.Results;

namespace ErgApp.App.History;

public sealed partial class HistoryItemViewModel : ObservableObject
{
    public HistoryItemViewModel(CompletedWorkout workout)
    {
        ArgumentNullException.ThrowIfNull(workout);
        Workout = workout;
        Summary.Show(workout);
        Date = workout.StartedAt.ToLocalTime().ToString(AppResources.DateFormat, CultureInfo.CurrentCulture);
        Machines = string.Join(", ", workout.Plan.RequiredMachines);
    }

    public CompletedWorkout Workout { get; }

    public WorkoutSummaryViewModel Summary { get; } = new();

    public string Date { get; }

    public string Machines { get; }

    [ObservableProperty]
    public partial bool IsExpanded { get; private set; }

    [RelayCommand]
    private void Toggle() => IsExpanded = !IsExpanded;
}
