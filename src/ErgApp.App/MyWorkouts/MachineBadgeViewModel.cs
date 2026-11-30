using ErgApp.Domain.Machines;

namespace ErgApp.App.MyWorkouts;

/// <summary>The small coloured square of a machine, as in the editor's table.</summary>
public sealed record MachineBadgeViewModel(string Badge, string MachineKey)
{
    public static MachineBadgeViewModel For(MachineType machine)
    {
        return machine switch
        {
            MachineType.RowErg => new("R", "row"),
            MachineType.SkiErg => new("S", "ski"),
            MachineType.BikeErg => new("B", "bike"),
            _ => new("M", "manual"),
        };
    }
}
