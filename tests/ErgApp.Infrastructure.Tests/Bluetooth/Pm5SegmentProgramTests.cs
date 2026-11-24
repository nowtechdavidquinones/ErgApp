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
        byte[] frame = Pm5SegmentProgram.For(new DistanceTarget(Distance.FromMeters(500)));

        Assert.Equal(Pm5WorkoutProgram.FixedDistance(500, 500), frame);
    }

    [Fact]
    public void For_ATimeTarget_ProgramsThatTimeAsASingleSplit()
    {
        byte[] frame = Pm5SegmentProgram.For(new TimeTarget(TimeSpan.FromMinutes(2)));

        Assert.Equal(Pm5WorkoutProgram.FixedTime(TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(2)), frame);
    }

    [Fact]
    public void For_ACaloriesTarget_ProgramsThoseCaloriesAsASingleSplit()
    {
        byte[] frame = Pm5SegmentProgram.For(new CaloriesTarget(20));

        Assert.Equal(Pm5WorkoutProgram.FixedCalories(20, 20), frame);
    }

    [Fact]
    public void For_AnUnsupportedTarget_Throws()
    {
        Assert.Throws<NotSupportedException>(() => Pm5SegmentProgram.For(new UnsupportedTarget()));
    }

    private sealed record UnsupportedTarget : SegmentTarget;
}
