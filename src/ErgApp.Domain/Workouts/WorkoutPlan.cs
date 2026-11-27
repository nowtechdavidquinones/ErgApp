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
        EnsureEveryManualSegmentCanFinish();
    }

    public WorkoutPlanId Id { get; }

    public string Name { get; }

    public IReadOnlyList<WorkoutBlock> Blocks { get; }

    public WorkoutScoring Scoring { get; }

    public IReadOnlyList<PlannedSegment> OneRound { get; }

    public IReadOnlyList<WorkoutSegment> Segments => [.. OneRound.Select(planned => planned.Segment)];

    public TransitionTiming TransitionTiming => Scoring.TransitionTiming;

    public bool IsAmrap => Scoring is AmrapScoring;

    public bool IsIntervals => Scoring is IntervalsScoring;

    public IReadOnlyList<MachineType> RequiredMachines => [.. OneRound.Select(planned => planned.Segment.Machine).OfType<MachineType>().Distinct()];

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

    private void EnsureEveryManualSegmentCanFinish()
    {
        if (OneRound.All(planned => planned.Segment.IsManual))
        {
            throw new ArgumentException("A workout plan needs at least one machine segment.", "blocks");
        }

        for (int index = 0; index < OneRound.Count; index++)
        {
            if (!OneRound[index].Segment.IsManual)
            {
                continue;
            }

            PlannedSegment? next = index + 1 < OneRound.Count ? OneRound[index + 1] : IsAmrap ? OneRound[0] : null;
            if (next is null)
            {
                throw new ArgumentException("A for-time workout cannot end with a manual segment, because nothing would end it.", "blocks");
            }

            if (next.Segment.IsManual)
            {
                throw new ArgumentException("A manual segment must be followed by a machine segment, which is what ends it.", "blocks");
            }
        }
    }
}
