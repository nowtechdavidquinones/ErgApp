using ErgApp.Domain.Machines;

namespace ErgApp.Domain.Workouts;

public sealed record WorkoutSegment
{
    public WorkoutSegment(SegmentActivity activity, SegmentTarget target)
    {
        ArgumentNullException.ThrowIfNull(activity);
        ArgumentNullException.ThrowIfNull(target);
        Activity = activity;
        Target = target;
    }

    public WorkoutSegment(MachineType machine, SegmentTarget target)
        : this(new ErgActivity(machine), target)
    {
    }

    public SegmentActivity Activity { get; }

    public SegmentTarget Target { get; }

    public MachineType? Machine => (Activity as ErgActivity)?.Machine;

    public bool IsManual => Activity is ManualActivity;
}
