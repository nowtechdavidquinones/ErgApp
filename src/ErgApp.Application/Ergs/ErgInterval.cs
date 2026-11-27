using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Ergs;

/// <summary>A segment as a machine takes it in a program: its target and the rest the machine counts after it.</summary>
public sealed record ErgInterval
{
    public ErgInterval(SegmentTarget target, TimeSpan restAfter = default, SegmentTarget? split = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentOutOfRangeException.ThrowIfLessThan(restAfter, TimeSpan.Zero);
        Target = target;
        RestAfter = restAfter;
        Split = split;
    }

    public SegmentTarget Target { get; }

    public TimeSpan RestAfter { get; }

    /// <summary>The split the monitor shows and logs, for a piece on its own; none means the whole piece is one split.</summary>
    public SegmentTarget? Split { get; }
}
