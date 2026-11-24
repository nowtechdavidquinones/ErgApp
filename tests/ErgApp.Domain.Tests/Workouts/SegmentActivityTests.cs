using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.Domain.Tests.Workouts;

public sealed class SegmentActivityTests
{
    [Fact]
    public void ErgActivity_WithUnknownMachine_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ErgActivity((MachineType)99));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ManualActivity_WithBlankName_Throws(string name)
    {
        Assert.Throws<ArgumentException>(() => new ManualActivity(name));
    }

    [Fact]
    public void ManualActivity_TrimsItsName()
    {
        Assert.Equal("Correr", new ManualActivity("  Correr ").Name);
    }

    [Fact]
    public void WorkoutSegment_OnAMachine_KnowsItsMachine()
    {
        WorkoutSegment segment = new(MachineType.BikeErg, new DistanceTarget(Distance.FromMeters(1000)));

        Assert.Equal(new ErgActivity(MachineType.BikeErg), segment.Activity);
        Assert.Equal(MachineType.BikeErg, segment.Machine);
        Assert.False(segment.IsManual);
    }

    [Fact]
    public void WorkoutSegment_Manual_HasNoMachine()
    {
        WorkoutSegment run = new(new ManualActivity("Correr"), new DistanceTarget(Distance.FromMeters(500)));

        Assert.Null(run.Machine);
        Assert.True(run.IsManual);
    }

    [Fact]
    public void WorkoutSegment_WithoutActivity_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new WorkoutSegment((SegmentActivity)null!, new DistanceTarget(Distance.FromMeters(500))));
    }

    [Fact]
    public void RequiredMachines_IgnoresManualSegments()
    {
        WorkoutPlan plan = new(
            "Correr y remo",
            [new WorkoutSegment(new ManualActivity("Correr"), new DistanceTarget(Distance.FromMeters(500))), new WorkoutSegment(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500)))],
            TransitionTiming.Included);

        Assert.Equal([MachineType.RowErg], plan.RequiredMachines);
    }
}
