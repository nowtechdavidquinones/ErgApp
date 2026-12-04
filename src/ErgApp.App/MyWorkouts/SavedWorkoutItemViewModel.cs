using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout;
using ErgApp.Application.SavedWorkouts;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.MyWorkouts;

public sealed partial class SavedWorkoutItemViewModel : ObservableObject
{
    private readonly MyWorkoutsViewModel _owner;

    internal SavedWorkoutItemViewModel(SavedWorkoutEntry entry, MyWorkoutsViewModel owner)
    {
        _owner = owner;
        Plan = entry.Workout.Plan;
        LastTouchedAt = entry.LastTouchedAt;
        IsFavorite = entry.Workout.IsFavorite;
        Machines = [.. Plan.RequiredMachines.Select(MachineBadgeViewModel.For)];
        Summary = WorkoutEditorViewModel.Describe(Plan);
        if (entry.LastDone is { } done)
        {
            WorkoutSummaryViewModel result = new();
            result.Show(done);
            string date = done.StartedAt.ToLocalTime().ToString(AppResources.DateFormat, CultureInfo.CurrentCulture);
            LastDone = Localized.Format(AppResources.MyWorkoutsLastDone, date, result.Headline);
        }
        else
        {
            LastDone = AppResources.MyWorkoutsNeverDone;
        }
    }

    public WorkoutPlan Plan { get; }

    /// <summary>Only the athlete's own workouts are shared by link, never a copy of a WOD's or a contest's.</summary>
    public bool CanShare => Application.Cloud.WorkoutSharing.CanShare(Plan);

    /// <summary>When it was last saved or done: the order of «recent».</summary>
    public DateTimeOffset LastTouchedAt { get; }

    public string Name => Plan.Name;

    public string Summary { get; }

    public string LastDone { get; }

    public IReadOnlyList<MachineBadgeViewModel> Machines { get; }

    [ObservableProperty]
    public partial bool IsFavorite { get; internal set; }

    internal bool Matches(string search, MyWorkoutsFilter filter)
    {
        bool byName = search.Length == 0 || Name.Contains(search, StringComparison.CurrentCultureIgnoreCase);
        bool byFilter = filter switch
        {
            MyWorkoutsFilter.Favorites => IsFavorite,
            MyWorkoutsFilter.Row => Plan.RequiredMachines is [Domain.Machines.MachineType.RowErg],
            MyWorkoutsFilter.Ski => Plan.RequiredMachines is [Domain.Machines.MachineType.SkiErg],
            MyWorkoutsFilter.Bike => Plan.RequiredMachines is [Domain.Machines.MachineType.BikeErg],
            MyWorkoutsFilter.Several => Plan.RequiredMachines.Count > 1,
            _ => true,
        };
        return byName && byFilter;
    }

    [RelayCommand]
    private Task EditAsync() => _owner.EditAsync(this);

    [RelayCommand]
    private Task StartAsync() => _owner.StartAsync(this);

    [RelayCommand]
    private Task ToggleFavoriteAsync() => _owner.ToggleFavoriteAsync(this);

    [RelayCommand]
    private Task DeleteAsync() => _owner.DeleteAsync(this);

    [RelayCommand]
    private Task ShareAsync() => _owner.ShareAsync(this);
}
