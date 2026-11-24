using System.Diagnostics.CodeAnalysis;

using ErgApp.Concept2.Bluetooth;
using ErgApp.Domain.Machines;

namespace ErgApp.Infrastructure.Bluetooth;

internal static class Pm5MachineFamilyExtensions
{
    public static bool TryToMachineType(this Pm5MachineFamily family, [NotNullWhen(true)] out MachineType? machine)
    {
        machine = family switch
        {
            Pm5MachineFamily.Rower => MachineType.RowErg,
            Pm5MachineFamily.SkiErg => MachineType.SkiErg,
            Pm5MachineFamily.BikeErg => MachineType.BikeErg,
            _ => null,
        };

        return machine is not null;
    }
}
