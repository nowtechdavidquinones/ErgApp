using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.Domain.Tests.Workouts;

public sealed class WorkoutPlanStructureTests
{
    private static readonly WorkoutSegment s_ski = Erg(MachineType.SkiErg, 500);
    private static readonly WorkoutSegment s_row = Erg(MachineType.RowErg, 500);
    private static readonly WorkoutSegment s_run = new(new ManualActivity("Correr"), new DistanceTarget(Distance.FromMeters(500)));
    private static readonly WorkoutSegment s_bike = Erg(MachineType.BikeErg, 1000);
    private static readonly ForTimeScoring s_forTime = new(TransitionTiming.Included);

    [Fact]
    public void OneRound_ExpandsEveryBlockAndItsRounds()
    {
        WorkoutPlan plan = Plan([new WorkoutBlock([s_ski, s_row, s_run, s_bike], rounds: 2), new WorkoutBlock([s_row], rounds: 1)], s_forTime);

        Assert.Equal([s_ski, s_row, s_run, s_bike, s_ski, s_row, s_run, s_bike, s_row], plan.Segments);
        Assert.Equal(Enumerable.Range(1, 9), plan.OneRound.Select(planned => planned.Position));
        Assert.Equal([1, 1, 1, 1, 2, 2, 2, 2, 1], plan.OneRound.Select(planned => planned.Round));
        Assert.Equal([1, 1, 1, 1, 1, 1, 1, 1, 2], plan.OneRound.Select(planned => planned.Block));
    }

    [Fact]
    public void Sequence_ForTime_EndsAfterOneRound()
    {
        WorkoutPlan plan = Plan([new WorkoutBlock([s_ski, s_row], rounds: 2)], s_forTime);

        Assert.Equal(plan.OneRound, plan.Sequence());
    }

    [Fact]
    public void Sequence_Amrap_RepeatsTheRoundNumberingPositionsAndRounds()
    {
        WorkoutPlan plan = Plan([new WorkoutBlock([s_ski, s_run, s_row], rounds: 1)], new AmrapScoring(TimeSpan.FromMinutes(20)));

        PlannedSegment[] firstSeven = [.. plan.Sequence().Take(7)];

        Assert.Equal([s_ski, s_run, s_row, s_ski, s_run, s_row, s_ski], firstSeven.Select(planned => planned.Segment));
        Assert.Equal(Enumerable.Range(1, 7), firstSeven.Select(planned => planned.Position));
        Assert.Equal([1, 1, 1, 2, 2, 2, 3], firstSeven.Select(planned => planned.Round));
    }

    [Fact]
    public void SegmentAt_Amrap_FindsAnyPositionWithItsRound()
    {
        WorkoutPlan plan = Plan([new WorkoutBlock([s_ski, s_run, s_row], rounds: 1)], new AmrapScoring(TimeSpan.FromMinutes(20)));

        Assert.Equal(new PlannedSegment(Position: 38, Block: 1, Round: 13, s_run), plan.SegmentAt(38));
    }

    [Fact]
    public void SegmentAt_ForTime_PastTheEnd_IsNothing()
    {
        WorkoutPlan plan = Plan([new WorkoutBlock([s_ski, s_row], rounds: 1)], s_forTime);

        Assert.Equal(s_row, plan.SegmentAt(2)?.Segment);
        Assert.Null(plan.SegmentAt(3));
    }

    [Fact]
    public void SegmentAt_WithANonPositivePosition_Throws()
    {
        WorkoutPlan plan = Plan([new WorkoutBlock([s_ski], rounds: 1)], s_forTime);

        Assert.Throws<ArgumentOutOfRangeException>(() => plan.SegmentAt(0));
    }

    [Fact]
    public void AForTimeWorkout_CanEndWithAStationOffTheMachines_WhichTheAthleteCloses()
    {
        WorkoutPlan plan = Plan([new WorkoutBlock([s_row, s_run], rounds: 1)], s_forTime);

        Assert.Equal((false, true), (plan.EndsByHand(1), plan.EndsByHand(2)));
    }

    [Fact]
    public void Constructor_AmrapEndingWithAManualSegment_IsValidBecauseTheRoundStartsAgain()
    {
        WorkoutPlan plan = Plan([new WorkoutBlock([s_row, s_run], rounds: 1)], new AmrapScoring(TimeSpan.FromMinutes(10)));

        Assert.True(plan.IsAmrap);
    }

    [Fact]
    public void TwoStationsOffTheMachinesInARow_TheFirstClosesByHand_AndARunBeforeAMachineClosesByItself()
    {
        WorkoutSegment burpees = new(new ManualActivity("Burpees", "burpee"), new RepsTarget(15));

        WorkoutPlan plan = Plan([new WorkoutBlock([s_run, burpees, s_row], rounds: 1)], s_forTime);

        Assert.Equal([true, false, false], [plan.EndsByHand(1), plan.EndsByHand(2), plan.EndsByHand(3)]);
    }

    [Fact]
    public void AWorkoutWithoutMachines_IsValid_AndEveryStationClosesByHand()
    {
        WorkoutSegment snatch = new(new ManualActivity("Snatch", "snatch"), new RepsTarget(5)) { LoadKilograms = 40.3 };
        WorkoutSegment toesToBar = new(new ManualActivity("Toes to bar", "toes_to_bar"), new RepsTarget(10));

        WorkoutPlan plan = Plan([new WorkoutBlock([snatch, toesToBar], rounds: 1)], new AmrapScoring(TimeSpan.FromMinutes(10)));

        Assert.False(plan.UsesMachines);
        Assert.Empty(plan.RequiredMachines);
        Assert.True(plan.EndsByHand(1) && plan.EndsByHand(2) && plan.EndsByHand(3));
        Assert.Equal(40.5, snatch.LoadKilograms);
    }

    [Fact]
    public void RepetitionsAndLoads_AreOnlyForStationsOffTheMachines_AndMovementsComeFromTheCatalogue()
    {
        Assert.Throws<ArgumentException>(() => new WorkoutSegment(MachineType.RowErg, new RepsTarget(10)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new WorkoutSegment(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500))) { LoadKilograms = 20 });
        Assert.Throws<ArgumentException>(() => new ManualActivity("Salto", "salto_mortal"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RepsTarget(0));
        Assert.Equal("Muscle-ups", new ManualActivity(" Muscle-ups ", "muscle_up").Name);
    }

    [Fact]
    public void Constructor_WithDefaultId_Throws()
    {
        Assert.Throws<ArgumentException>(() => new WorkoutPlan(default, "Sin id", [new WorkoutBlock([s_row], rounds: 1)], s_forTime));
    }

    [Fact]
    public void Constructor_WithoutBlocks_Throws()
    {
        Assert.Throws<ArgumentException>(() => Plan([], s_forTime));
    }

    [Fact]
    public void SimpleConstructor_IsOneRoundForTimeWithoutCap()
    {
        WorkoutPlan plan = new("Sencillo", [s_ski, s_row], TransitionTiming.Excluded);

        WorkoutBlock block = Assert.Single(plan.Blocks);
        Assert.Equal(1, block.Rounds);
        Assert.Equal(new ForTimeScoring(TransitionTiming.Excluded), plan.Scoring);
        Assert.Null(plan.Scoring.TimeCap);
    }

    [Fact]
    public void Amrap_AlwaysCountsTransitions()
    {
        Assert.Equal(TransitionTiming.Included, new AmrapScoring(TimeSpan.FromMinutes(12)).TransitionTiming);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Scoring_WithNonPositiveTimeCap_Throws(int minutes)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new AmrapScoring(TimeSpan.FromMinutes(minutes)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ForTimeScoring(TransitionTiming.Included, TimeSpan.FromMinutes(minutes)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(WorkoutBlock.MaximumRounds + 1)]
    public void Block_WithInvalidRounds_Throws(int rounds)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new WorkoutBlock([s_row], rounds));
    }

    [Fact]
    public void Block_WithoutSegments_Throws()
    {
        Assert.Throws<ArgumentException>(() => new WorkoutBlock([], rounds: 1));
    }

    private static WorkoutPlan Plan(WorkoutBlock[] blocks, WorkoutScoring scoring)
    {
        return new WorkoutPlan(WorkoutPlanId.New(), "Entreno", blocks, scoring);
    }

    private static WorkoutSegment Erg(MachineType machine, int meters)
    {
        return new WorkoutSegment(machine, new DistanceTarget(Distance.FromMeters(meters)));
    }
}
