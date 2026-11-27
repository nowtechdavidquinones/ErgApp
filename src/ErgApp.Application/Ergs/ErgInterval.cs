using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Ergs;

/// <summary>A segment as a machine takes it in a program: its target and the rest the machine counts after it.</summary>
public sealed record ErgInterval
{
    public ErgInterval(SegmentTarget target, TimeSpan restAfter = default)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentOutOfRangeException.ThrowIfLessThan(restAfter, TimeSpan.Zero);
        Target = target;
        RestAfter = restAfter;
    }

    public SegmentTarget Target { get; }

    public TimeSpan RestAfter { get; }
}
