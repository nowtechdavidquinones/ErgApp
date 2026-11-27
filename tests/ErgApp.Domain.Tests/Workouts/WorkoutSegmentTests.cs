using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.Domain.Tests.Workouts;

public sealed class WorkoutSegmentTests
{
    private static readonly SegmentTarget s_fiveHundredMeters = new DistanceTarget(Distance.FromMeters(500));

    [Fact]
    public void Constructor_WithoutTarget_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new WorkoutSegment(MachineType.RowErg, null!));
    }

    [Fact]
    public void Constructor_WithUnknownMachine_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new WorkoutSegment((MachineType)99, s_fiveHundredMeters));
    }

    [Fact]
    public void Constructor_WithAManualActivityAndCalories_Throws()
    {
        Assert.Throws<ArgumentException>(() => new WorkoutSegment(new ManualActivity("Correr"), new CaloriesTarget(20)));
    }

    [Fact]
    public void Constructor_WithAMachineAndCalories_KeepsTheTarget()
    {
        WorkoutSegment segment = new(MachineType.BikeErg, new CaloriesTarget(20));

        Assert.Equal(new CaloriesTarget(20), segment.Target);
    }

    [Fact]
    public void Constructor_KeepsMachineAndTarget()
    {
        WorkoutSegment segment = new(MachineType.SkiErg, s_fiveHundredMeters);

        Assert.Equal(MachineType.SkiErg, segment.Machine);
        Assert.Equal(s_fiveHundredMeters, segment.Target);
    }

    [Fact]
    public void Constructor_WithoutRest_HasNone()
    {
        WorkoutSegment segment = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500)));

        Assert.Equal(TimeSpan.Zero, segment.RestAfter);
        Assert.False(segment.HasRest);
    }

    [Fact]
    public void Constructor_WithARest_KeepsIt()
    {
        WorkoutSegment segment = new(MachineType.RowErg, new TimeTarget(TimeSpan.FromSeconds(30)), TimeSpan.FromSeconds(30));

        Assert.Equal(TimeSpan.FromSeconds(30), segment.RestAfter);
        Assert.True(segment.HasRest);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(601)]
    public void Constructor_WithARestOutsideZeroToTenMinutes_Throws(int seconds)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new WorkoutSegment(MachineType.RowErg, new TimeTarget(TimeSpan.FromSeconds(30)), TimeSpan.FromSeconds(seconds)));
    }

    [Fact]
    public void Constructor_WithARestThatIsNotWholeSeconds_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new WorkoutSegment(MachineType.RowErg, new TimeTarget(TimeSpan.FromSeconds(30)), TimeSpan.FromSeconds(1.5)));
    }

    [Fact]
    public void Constructor_AManualSegmentWithARest_Throws()
    {
        Assert.Throws<ArgumentException>(() => new WorkoutSegment(new ManualActivity("Burpees"), new TimeTarget(TimeSpan.FromSeconds(30)), TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public void Equality_TakesTheRestIntoAccount()
    {
        WorkoutSegment withRest = new(MachineType.RowErg, new TimeTarget(TimeSpan.FromSeconds(30)), TimeSpan.FromSeconds(30));

        Assert.NotEqual(new WorkoutSegment(MachineType.RowErg, new TimeTarget(TimeSpan.FromSeconds(30))), withRest);
    }
}
