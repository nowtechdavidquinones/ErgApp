using ErgApp.Domain.Machines;

namespace ErgApp.Domain.Workouts;

public sealed record ErgActivity : SegmentActivity
{
    public ErgActivity(MachineType machine)
    {
        if (!Enum.IsDefined(machine))
        {
            throw new ArgumentOutOfRangeException(nameof(machine), machine, "Unknown machine type.");
        }

        Machine = machine;
    }

    public MachineType Machine { get; }
}
