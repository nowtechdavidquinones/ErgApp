using System.Collections.Immutable;

using ErgApp.Domain.Machines;

namespace ErgApp.Domain.Workouts;

public sealed class WorkoutPlan
{
    public WorkoutPlan(string name, IEnumerable<WorkoutSegment> segments, TransitionTiming transitionTiming)
        : this(WorkoutPlanId.New(), name, [new WorkoutBlock(segments, rounds: 1)], new ForTimeScoring(transitionTiming))
    {
    }

    public WorkoutPlan(WorkoutPlanId id, string name, IEnumerable<WorkoutBlock> blocks, WorkoutScoring scoring)
    {
        if (id == default)
        {
            throw new ArgumentException("A workout plan needs an id.", nameof(id));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(blocks);
        ArgumentNullException.ThrowIfNull(scoring);

        ImmutableArray<WorkoutBlock> orderedBlocks = [.. blocks];
        if (orderedBlocks.IsEmpty)
        {
            throw new ArgumentException("A workout plan needs at least one block.", nameof(blocks));
        }

        if (orderedBlocks.Any(block => block is null))
        {
            throw new ArgumentException("A workout plan cannot contain empty blocks.", nameof(blocks));
        }

        Id = id;
        Name = name.Trim();
        Blocks = orderedBlocks;
        Scoring = scoring;
        OneRound = Expand(orderedBlocks);
    }

    public WorkoutPlanId Id { get; }

    /// <summary>
    /// Someone else's workout, or a copy of one: a WOD, a contest, a shared workout. It can be done and kept, never
    /// shared on, so that nobody opens a ranking of their own on another's workout.
    /// </summary>
    public bool IsBorrowed { get; init; }

    /// <summary>The same workout under another id and name, still borrowed if it was.</summary>
    public WorkoutPlan CopyAs(WorkoutPlanId id, string name) => new(id, name, Blocks, Scoring) { IsBorrowed = IsBorrowed };

    public string Name { get; }

    public IReadOnlyList<WorkoutBlock> Blocks { get; }

    public WorkoutScoring Scoring { get; }

    public IReadOnlyList<PlannedSegment> OneRound { get; }

    public IReadOnlyList<WorkoutSegment> Segments => [.. OneRound.Select(planned => planned.Segment)];

    public TransitionTiming TransitionTiming => Scoring.TransitionTiming;

    public bool IsAmrap => Scoring is AmrapScoring;

    public bool IsIntervals => Scoring is IntervalsScoring;

    public IReadOnlyList<MachineType> RequiredMachines => [.. OneRound.Select(planned => planned.Segment.Machine).OfType<MachineType>().Distinct()];

    /// <summary>A workout with no machine at all (snatches and toes-to-bar): no monitor to connect, the athlete marks each station.</summary>
    public bool UsesMachines => OneRound.Any(planned => planned.Segment.Machine is not null);

    /// <summary>
    /// Whether the athlete has to say when the station at that position is done: a station off the machines followed by
    /// another one, or the last one. One followed by a machine ends by itself when the athlete starts on the machine.
    /// </summary>
    public bool EndsByHand(int position)
    {
        if (SegmentAt(position) is not { Segment.IsManual: true })
        {
            return false;
        }

        return SegmentAt(position + 1) is not PlannedSegment next || next.Segment.IsManual;
    }

    public IEnumerable<PlannedSegment> Sequence()
    {
        for (int position = 1; SegmentAt(position) is PlannedSegment planned; position++)
        {
            yield return planned;
        }
    }

    public PlannedSegment? SegmentAt(int position)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(position);
        if (!IsAmrap)
        {
            return position <= OneRound.Count ? OneRound[position - 1] : null;
        }

        int indexInRound = (position - 1) % OneRound.Count;
        int round = ((position - 1) / OneRound.Count) + 1;
        return OneRound[indexInRound] with { Position = position, Round = round };
    }

    private static ImmutableArray<PlannedSegment> Expand(ImmutableArray<WorkoutBlock> blocks)
    {
        ImmutableArray<PlannedSegment>.Builder expanded = ImmutableArray.CreateBuilder<PlannedSegment>();
        for (int blockIndex = 0; blockIndex < blocks.Length; blockIndex++)
        {
            for (int round = 1; round <= blocks[blockIndex].Rounds; round++)
            {
                foreach (WorkoutSegment segment in blocks[blockIndex].Segments)
                {
                    expanded.Add(new PlannedSegment(expanded.Count + 1, blockIndex + 1, round, segment));
                }
            }
        }

        return expanded.ToImmutable();
    }
}
