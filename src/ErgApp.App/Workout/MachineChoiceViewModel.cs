using System.Collections.ObjectModel;
using System.ComponentModel;

using ErgApp.App.Bluetooth;
using ErgApp.App.Resources.Strings;
using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;

namespace ErgApp.App.Workout;

/// <summary>
/// Which PM5 each machine of the workout uses: found by a search, picked per machine, and remembered for the next
/// workout that uses the same machine.
/// </summary>
public sealed class MachineChoiceViewModel(ErgSearch search)
{
    private readonly Dictionary<MachineType, DiscoveredErg> _chosen = [];

    public ObservableCollection<DiscoveredErg> FoundErgs { get; } = [];

    public ObservableCollection<MachineAssignmentViewModel> Assignments { get; } = [];

    /// <summary>A monitor was picked for a machine: whether the workout can start may have changed.</summary>
    public event EventHandler? Changed;

    /// <summary>Every machine has its monitor.</summary>
    public bool IsComplete => Assignments.All(assignment => assignment.SelectedErg is not null);

    public Dictionary<MachineType, DiscoveredErg> Selected() => Assignments.ToDictionary(assignment => assignment.Machine, assignment => assignment.SelectedErg!);

    /// <summary>Looks for monitors, saying how it goes; gives back the line to show once it is over.</summary>
    public async Task<string> SearchAsync(Action<string> showStatus)
        => await search.SearchAsync(FoundErgs, showStatus) ?? (FoundErgs.Count == 0 ? AppResources.NoPm5Found : AppResources.ChoosePm5PerMachine);

    /// <summary>One choice per machine the workout uses, each starting from the monitor picked for it last time.</summary>
    public void For(IEnumerable<MachineType> machines)
    {
        ArgumentNullException.ThrowIfNull(machines);
        foreach (MachineAssignmentViewModel assignment in Assignments)
        {
            assignment.PropertyChanged -= OnAssignmentChanged;
        }

        Assignments.Clear();
        foreach (MachineType machine in machines)
        {
            MachineAssignmentViewModel assignment = new(machine, FoundErgs)
            {
                SelectedErg = _chosen.GetValueOrDefault(machine),
            };
            assignment.PropertyChanged += OnAssignmentChanged;
            Assignments.Add(assignment);
        }
    }

    private void OnAssignmentChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (sender is MachineAssignmentViewModel { SelectedErg: DiscoveredErg erg } assignment)
        {
            _chosen[assignment.Machine] = erg;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }
}
