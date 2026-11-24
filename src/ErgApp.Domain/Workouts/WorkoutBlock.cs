using System.Collections.Immutable;

namespace ErgApp.Domain.Workouts;

public sealed class WorkoutBlock
{
    public const int MaximumRounds = 100;

    public WorkoutBlock(IEnumerable<WorkoutSegment> segments, int rounds)
    {
        ArgumentNullException.ThrowIfNull(segments);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rounds);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rounds, MaximumRounds);

        ImmutableArray<WorkoutSegment> orderedSegments = [.. segments];
        if (orderedSegments.IsEmpty)
        {
            throw new ArgumentException("A workout block needs at least one segment.", nameof(segments));
        }

        if (orderedSegments.Any(segment => segment is null))
        {
            throw new ArgumentException("A workout block cannot contain empty segments.", nameof(segments));
        }

        Segments = orderedSegments;
        Rounds = rounds;
    }

    public IReadOnlyList<WorkoutSegment> Segments { get; }

    public int Rounds { get; }
}
