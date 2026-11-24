using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.Domain.Tests.Workouts;

public sealed class WorkoutPlanTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_WithBlankName_Throws(string name)
    {
        Assert.Throws<ArgumentException>(() => new WorkoutPlan(name, [Segment(MachineType.RowErg)], TransitionTiming.Included));
    }

    [Fact]
    public void Constructor_WithoutSegments_Throws()
    {
        Assert.Throws<ArgumentException>(() => new WorkoutPlan("Vacío", [], TransitionTiming.Included));
    }

    [Fact]
    public void Constructor_WithNullSegment_Throws()
    {
        Assert.Throws<ArgumentException>(() => new WorkoutPlan("Roto", [Segment(MachineType.RowErg), null!], TransitionTiming.Included));
    }

    [Fact]
    public void Constructor_WithUnknownTransitionTiming_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new WorkoutPlan("Raro", [Segment(MachineType.RowErg)], (TransitionTiming)99));
    }

    [Fact]
    public void Constructor_TrimsName()
    {
        WorkoutPlan plan = new("  Martes  ", [Segment(MachineType.RowErg)], TransitionTiming.Included);

        Assert.Equal("Martes", plan.Name);
    }

    [Fact]
    public void Segments_KeepTheirOrder()
    {
        WorkoutSegment ski = Segment(MachineType.SkiErg);
        WorkoutSegment row = Segment(MachineType.RowErg);

        WorkoutPlan plan = new("Ski y remo", [ski, row], TransitionTiming.Excluded);

        Assert.Equal([ski, row], plan.Segments);
    }

    [Fact]
    public void Segments_AreNotAffectedByChangesToTheOriginalList()
    {
        List<WorkoutSegment> segments = [Segment(MachineType.RowErg)];
        WorkoutPlan plan = new("Remo", segments, TransitionTiming.Included);

        segments.Add(Segment(MachineType.BikeErg));

        Assert.Single(plan.Segments);
    }

    [Fact]
    public void RequiredMachines_ListsEachMachineOnceInOrderOfFirstUse()
    {
        WorkoutPlan plan = new(
            "Vueltas",
            [Segment(MachineType.SkiErg), Segment(MachineType.RowErg), Segment(MachineType.SkiErg), Segment(MachineType.RowErg)],
            TransitionTiming.Included);

        Assert.Equal([MachineType.SkiErg, MachineType.RowErg], plan.RequiredMachines);
    }

    private static WorkoutSegment Segment(MachineType machine)
    {
        return new WorkoutSegment(machine, new DistanceTarget(Distance.FromMeters(500)));
    }
}
