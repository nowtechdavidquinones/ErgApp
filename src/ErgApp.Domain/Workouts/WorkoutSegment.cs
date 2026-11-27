using ErgApp.Domain.Machines;

namespace ErgApp.Domain.Workouts;

public sealed record WorkoutSegment
{
    /// <summary>The longest rest after a segment, as in ErgZone's editor; the PM5 counts rests in whole seconds.</summary>
    public static readonly TimeSpan MaximumRest = TimeSpan.FromMinutes(10);

    public WorkoutSegment(SegmentActivity activity, SegmentTarget target, TimeSpan restAfter = default)
    {
        ArgumentNullException.ThrowIfNull(activity);
        ArgumentNullException.ThrowIfNull(target);
        if (activity is ManualActivity && target is CaloriesTarget)
        {
            throw new ArgumentException("Only a machine can measure calories, so a manual activity cannot have a calories target.", nameof(target));
        }

        if (restAfter < TimeSpan.Zero || restAfter > MaximumRest || restAfter.Ticks % TimeSpan.TicksPerSecond != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(restAfter), restAfter, "A rest goes from 0 to 10:00 in whole seconds.");
        }

        if (restAfter > TimeSpan.Zero && activity is ManualActivity)
        {
            throw new ArgumentException("A manual segment ends when the next machine starts, so it cannot have a rest after it.", nameof(restAfter));
        }

        Activity = activity;
        Target = target;
        RestAfter = restAfter;
    }

    public WorkoutSegment(MachineType machine, SegmentTarget target, TimeSpan restAfter = default)
        : this(new ErgActivity(machine), target, restAfter)
    {
    }

    public SegmentActivity Activity { get; }

    public SegmentTarget Target { get; }

    /// <summary>The rest after the segment: the monitor counts it when the next segment is on the same machine, the phone otherwise.</summary>
    public TimeSpan RestAfter { get; }

    public bool HasRest => RestAfter > TimeSpan.Zero;

    public MachineType? Machine => (Activity as ErgActivity)?.Machine;

    public bool IsManual => Activity is ManualActivity;
}
