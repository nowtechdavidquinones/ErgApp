using ErgApp.Application.Ergs;
using ErgApp.Concept2.Bluetooth;
using ErgApp.Domain.Machines;
using ErgApp.Concept2.Csafe;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;
using ErgApp.Infrastructure.Bluetooth;

namespace ErgApp.Infrastructure.Tests.Bluetooth;

public sealed class Pm5SegmentProgramTests
{
    [Fact]
    public void For_ADistanceTarget_ProgramsThatDistanceAsASingleSplit()
    {
        byte[] frame = Pm5SegmentProgram.For(new DistanceTarget(Distance.FromMeters(500)), MachineType.RowErg);

        Assert.Equal(Pm5WorkoutProgram.FixedDistance(500, 500), frame);
    }

    [Fact]
    public void For_ATimeTarget_ProgramsThatTimeAsASingleSplit()
    {
        byte[] frame = Pm5SegmentProgram.For(new TimeTarget(TimeSpan.FromMinutes(2)), MachineType.RowErg);

        Assert.Equal(Pm5WorkoutProgram.FixedTime(TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(2)), frame);
    }

    [Fact]
    public void For_ACaloriesTarget_ProgramsThoseCaloriesAsASingleSplit()
    {
        byte[] frame = Pm5SegmentProgram.For(new CaloriesTarget(20), MachineType.RowErg);

        Assert.Equal(Pm5WorkoutProgram.FixedCalories(20, 20), frame);
    }

    [Fact]
    public void For_OneSegmentWithoutRest_IsTheFixedWorkoutAsBefore()
    {
        Pm5SegmentProgram program = Pm5SegmentProgram.For([new ErgInterval(new DistanceTarget(Distance.FromMeters(500)))], MachineType.RowErg);

        Assert.Equal([Pm5WorkoutProgram.FixedDistance(500, 500)], program.Frames);
        Assert.Equal(Pm5WorkoutType.FixedDistanceSplits, program.ExpectedType);
        Assert.False(program.IsVariableInterval);
    }

    [Fact]
    public void For_SeveralSegments_IsOneVariableIntervalWorkoutWithNoRestBetweenThem()
    {
        Pm5SegmentProgram program = Pm5SegmentProgram.For(
            [new ErgInterval(new DistanceTarget(Distance.FromMeters(1000))), new ErgInterval(new CaloriesTarget(15))],
            MachineType.BikeErg);

        Assert.Equal(Pm5WorkoutType.VariableInterval, program.ExpectedType);
        Assert.Equal(Pm5WorkoutProgram.VariableIntervals([Pm5Interval.OfDistance(1000), Pm5Interval.OfCalories(15)]), program.Frames);
    }

    [Fact]
    public void For_OneSegmentWithASplit_ProgramsThatSplit()
    {
        Pm5SegmentProgram program = Pm5SegmentProgram.For([new ErgInterval(new TimeTarget(TimeSpan.FromHours(2)), split: new TimeTarget(TimeSpan.FromMinutes(5)))], MachineType.BikeErg);

        Assert.Equal([Pm5WorkoutProgram.FixedTime(TimeSpan.FromHours(2), TimeSpan.FromMinutes(5))], program.Frames);
    }

    [Fact]
    public void For_OneSegmentWithASplitOutsideTheSpecification_KeepsASingleSplit()
    {
        Pm5SegmentProgram program = Pm5SegmentProgram.For([new ErgInterval(new DistanceTarget(Distance.FromMeters(500)), split: new DistanceTarget(Distance.FromMeters(50)))], MachineType.RowErg);

        Assert.Equal([Pm5WorkoutProgram.FixedDistance(500, 500)], program.Frames);
    }

    [Fact]
    public void For_OneSegmentWithARestThePm5Counts_IsAVariableInterval()
    {
        Pm5SegmentProgram program = Pm5SegmentProgram.For([new ErgInterval(new TimeTarget(TimeSpan.FromSeconds(30)), TimeSpan.FromSeconds(30))], MachineType.RowErg);

        Assert.True(program.IsVariableInterval);
    }

    [Fact]
    public void For_ASegmentOutsideThePm5Limits_ThrowsBeforeProgrammingAnything()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Pm5SegmentProgram.For(
            [new ErgInterval(new DistanceTarget(Distance.FromMeters(500))), new ErgInterval(new DistanceTarget(Distance.FromMeters(50)))],
            MachineType.RowErg));
    }

    [Fact]
    public void For_MoreThanFiftySegments_Throws()
    {
        ErgInterval[] segments = [.. Enumerable.Range(0, 51).Select(_ => new ErgInterval(new DistanceTarget(Distance.FromMeters(100))))];

        Assert.Throws<ArgumentOutOfRangeException>(() => Pm5SegmentProgram.For(segments, MachineType.RowErg));
    }

    [Fact]
    public void For_AnUnsupportedTarget_Throws()
    {
        Assert.Throws<NotSupportedException>(() => Pm5SegmentProgram.For(new UnsupportedTarget(), MachineType.RowErg));
    }

    [Theory]
    [InlineData(99)]
    [InlineData(50_001)]
    public void For_ADistanceOutsideWhatThePm5Accepts_ThrowsBeforeSendingAnything(int meters)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Pm5SegmentProgram.For(new DistanceTarget(Distance.FromMeters(meters)), MachineType.RowErg));
    }

    [Fact]
    public void For_ALongDistanceOnTheBikeErg_IsAcceptedUpTo100Km()
    {
        Assert.NotEmpty(Pm5SegmentProgram.For(new DistanceTarget(Distance.FromMeters(100_000)), MachineType.BikeErg));
    }

    [Fact]
    public void For_ATimeUnderTwentySeconds_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Pm5SegmentProgram.For(new TimeTarget(TimeSpan.FromSeconds(19)), MachineType.SkiErg));
    }

    private sealed record UnsupportedTarget : SegmentTarget;
}
