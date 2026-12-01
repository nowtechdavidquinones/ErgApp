using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout;
using ErgApp.Application.CompletedWorkouts;

namespace ErgApp.App.History;

/// <summary>The athlete's bests in the standard Concept2 tests, machine by machine, from the phone's history.</summary>
public sealed partial class PersonalBestsViewModel(ICompletedWorkoutRepository repository) : ObservableObject
{
    public ObservableCollection<PersonalBestRowViewModel> Rows { get; } = [];

    [ObservableProperty]
    public partial string Status { get; private set; } = string.Empty;

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<PersonalBest> bests = PersonalBests.Of(await repository.ListAsync(cancellationToken));
        Rows.Clear();
        string? machine = null;
        foreach (PersonalBest best in bests)
        {
            string name = WorkoutFormat.MachineName(best.Machine);
            Rows.Add(new PersonalBestRowViewModel(best, name != machine ? name : null));
            machine = name;
        }

        Status = Rows.Count == 0 ? AppResources.PersonalBestsEmpty : string.Empty;
    }
}

public sealed class PersonalBestRowViewModel(PersonalBest best, string? machineHeader)
{
    public string? MachineHeader { get; } = machineHeader;

    public bool HasHeader => MachineHeader is not null;

    public string Test { get; } = best.Event.IsDistance
        ? $"{best.Event.Meters.ToString("N0", CultureInfo.CurrentCulture)} m"
        : $"{(int)best.Event.Time.TotalMinutes} min";

    public string Value { get; } = best.Event.IsDistance ? WorkoutFormat.Time(best.Time) : $"{best.Meters.ToString("N0", CultureInfo.CurrentCulture)} m";

    public string When { get; } = best.DoneAt.ToLocalTime().ToString("d MMM yyyy", CultureInfo.CurrentCulture);
}
