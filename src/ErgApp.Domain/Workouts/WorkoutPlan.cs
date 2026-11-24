using System.Collections.Immutable;

using ErgApp.Domain.Machines;

namespace ErgApp.Domain.Workouts;

public sealed class WorkoutPlan
{
    public WorkoutPlan(string name, IEnumerable<WorkoutSegment> segments, TransitionTiming transitionTiming)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(segments);

        ImmutableArray<WorkoutSegment> orderedSegments = [.. segments];
        if (orderedSegments.IsEmpty)
        {
            throw new ArgumentException("A workout plan needs at least one segment.", nameof(segments));
        }

        if (orderedSegments.Any(segment => segment is null))
        {
            throw new ArgumentException("A workout plan cannot contain empty segments.", nameof(segments));
        }

        if (!Enum.IsDefined(transitionTiming))
        {
            throw new ArgumentOutOfRangeException(nameof(transitionTiming), transitionTiming, "Unknown transition timing.");
        }

        Name = name.Trim();
        Segments = orderedSegments;
        TransitionTiming = transitionTiming;
    }

    public string Name { get; }

    public IReadOnlyList<WorkoutSegment> Segments { get; }

    public TransitionTiming TransitionTiming { get; }

    public IReadOnlyList<MachineType> RequiredMachines => [.. Segments.Select(segment => segment.Machine).OfType<MachineType>().Distinct()];
}
