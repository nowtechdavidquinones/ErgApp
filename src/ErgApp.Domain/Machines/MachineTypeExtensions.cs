using ErgApp.Domain.Measures;

namespace ErgApp.Domain.Machines;

public static class MachineTypeExtensions
{
    private static readonly Distance s_fiveHundredMeters = Distance.FromMeters(500);
    private static readonly Distance s_oneThousandMeters = Distance.FromMeters(1000);

    public static Distance PaceReferenceDistance(this MachineType machine)
    {
        return machine switch
        {
            MachineType.RowErg => s_fiveHundredMeters,
            MachineType.SkiErg => s_fiveHundredMeters,
            MachineType.BikeErg => s_oneThousandMeters,
            _ => throw new ArgumentOutOfRangeException(nameof(machine), machine, "Unknown machine type."),
        };
    }
}
