using System.Diagnostics.CodeAnalysis;

using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;

namespace ErgApp.Infrastructure.Simulation;

public static class SimulatedErgs
{
    private static readonly Dictionary<string, MachineType> s_machines = new(StringComparer.Ordinal)
    {
        ["SIM-ROW"] = MachineType.RowErg,
        ["SIM-SKI"] = MachineType.SkiErg,
        ["SIM-BIKE"] = MachineType.BikeErg,
    };

    public static IReadOnlyList<DiscoveredErg> All { get; } =
        [.. s_machines.Keys.Select(serialNumber => new DiscoveredErg($"simulated:{serialNumber}", serialNumber))];

    public static bool TryFind(DiscoveredErg erg, [NotNullWhen(true)] out MachineType? machine)
    {
        ArgumentNullException.ThrowIfNull(erg);
        if (s_machines.TryGetValue(erg.SerialNumber, out MachineType found))
        {
            machine = found;
            return true;
        }

        machine = null;
        return false;
    }
}
