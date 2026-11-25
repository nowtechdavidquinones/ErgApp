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
