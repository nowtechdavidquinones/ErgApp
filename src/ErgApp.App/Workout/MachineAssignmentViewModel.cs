using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;

using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;

namespace ErgApp.App.Workout;

public sealed partial class MachineAssignmentViewModel : ObservableObject
{
    public MachineAssignmentViewModel(MachineType machine, ObservableCollection<DiscoveredErg> availableErgs)
    {
        Machine = machine;
        AvailableErgs = availableErgs;
    }

    public MachineType Machine { get; }

    public ObservableCollection<DiscoveredErg> AvailableErgs { get; }

    [ObservableProperty]
    public partial DiscoveredErg? SelectedErg { get; set; }
}
