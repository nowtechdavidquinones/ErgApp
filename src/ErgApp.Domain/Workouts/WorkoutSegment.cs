using ErgApp.Domain.Machines;

namespace ErgApp.Domain.Workouts;

public sealed record WorkoutSegment
{
    public WorkoutSegment(MachineType machine, SegmentTarget target)
    {
        if (!Enum.IsDefined(machine))
        {
            throw new ArgumentOutOfRangeException(nameof(machine), machine, "Unknown machine type.");
        }

        ArgumentNullException.ThrowIfNull(target);
        Machine = machine;
        Target = target;
    }

    public MachineType Machine { get; }

    public SegmentTarget Target { get; }
}
