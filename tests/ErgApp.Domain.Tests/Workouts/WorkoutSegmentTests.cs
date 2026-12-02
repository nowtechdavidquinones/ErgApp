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

    [Fact]
    public void TargetStrokeRate_WithinWhatTheMachineAllows_IsKept()
    {
        WorkoutSegment segment = new(MachineType.BikeErg, new TimeTarget(TimeSpan.FromMinutes(2))) { TargetStrokeRate = 90 };

        Assert.Equal(90, segment.TargetStrokeRate);
    }

    [Theory]
    [InlineData(9)]
    [InlineData(61)]
    public void TargetStrokeRate_OutsideTenToWhatTheRowerAllows_Throws(int rate)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new WorkoutSegment(MachineType.RowErg, new TimeTarget(TimeSpan.FromMinutes(2))) { TargetStrokeRate = rate });
    }

    [Fact]
    public void TargetStrokeRate_OnAManualSegment_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new WorkoutSegment(new ManualActivity("Correr"), new TimeTarget(TimeSpan.FromMinutes(2))) { TargetStrokeRate = 30 });
    }

    [Fact]
    public void StrokeRateCap_IsForAMachine_NeverBelowTheCadenceToHold_AndOnlyAHigherAverageBreaksIt()
    {
        WorkoutSegment capped = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500))) { TargetStrokeRate = 26, StrokeRateCap = 28 };

        Assert.Equal((false, true), (capped.IsBrokenBy(28), capped.IsBrokenBy(29)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new WorkoutSegment(MachineType.RowErg, new TimeTarget(TimeSpan.FromMinutes(2))) { TargetStrokeRate = 30, StrokeRateCap = 28 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new WorkoutSegment(MachineType.RowErg, new TimeTarget(TimeSpan.FromMinutes(2))) { StrokeRateCap = 28, TargetStrokeRate = 30 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new WorkoutSegment(new ManualActivity("Correr"), new TimeTarget(TimeSpan.FromMinutes(2))) { StrokeRateCap = 30 });
        Assert.False(new WorkoutSegment(MachineType.RowErg, new TimeTarget(TimeSpan.FromMinutes(2))).IsBrokenBy(60));
    }

    [Fact]
    public void Split_OfTheSameKindAndWithinTheLimits_IsKept()
    {
        WorkoutSegment segment = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(2000))) { Split = new DistanceTarget(Distance.FromMeters(500)) };

        Assert.Equal(new DistanceTarget(Distance.FromMeters(500)), segment.Split);
    }

    [Fact]
    public void Split_ShorterThanTheSpecificationAllows_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new WorkoutSegment(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(2000))) { Split = new DistanceTarget(Distance.FromMeters(50)) });
    }

    [Fact]
    public void Notes_AreTrimmedAndEmptyMeansNone()
    {
        Assert.Equal("Ritmo 1:50", new WorkoutSegment(MachineType.RowErg, s_fiveHundredMeters) { Notes = "  Ritmo 1:50 " }.Notes);
        Assert.Null(new WorkoutSegment(MachineType.RowErg, s_fiveHundredMeters) { Notes = "   " }.Notes);
    }

    [Fact]
    public void Notes_LongerThan200Characters_Throw()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new WorkoutSegment(MachineType.RowErg, s_fiveHundredMeters) { Notes = new string('a', 201) });
    }
}
