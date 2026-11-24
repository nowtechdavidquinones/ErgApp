using ErgApp.Application.Tests.Fakes;
using ErgApp.Application.Workouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Tests.Workouts;

public sealed class WorkoutErgsTests
{
    private static readonly WorkoutPlan s_skiAndRow = new(
        "Ski y remo",
        [Segment(MachineType.SkiErg), Segment(MachineType.RowErg)],
        TransitionTiming.Included);

    [Fact]
    public void Constructor_WithMissingMachine_Throws()
    {
        Assert.Throws<ArgumentException>(() => new WorkoutErgs(s_skiAndRow, [new FakeErgConnection(MachineType.SkiErg)]));
    }

    [Fact]
    public void Constructor_WithTwoConnectionsForTheSameMachine_Throws()
    {
        FakeErgConnection[] connections =
        [
            new(MachineType.SkiErg),
            new(MachineType.RowErg, serialNumber: "430000001"),
            new(MachineType.RowErg, serialNumber: "430000002"),
        ];

        Assert.Throws<ArgumentException>(() => new WorkoutErgs(s_skiAndRow, connections));
    }

    [Fact]
    public void Constructor_WithMachineTheWorkoutDoesNotUse_Throws()
    {
        FakeErgConnection[] connections = [new(MachineType.SkiErg), new(MachineType.RowErg), new(MachineType.BikeErg)];

        Assert.Throws<ArgumentException>(() => new WorkoutErgs(s_skiAndRow, connections));
    }

    [Fact]
    public void Constructor_WithNullConnection_Throws()
    {
        Assert.Throws<ArgumentException>(() => new WorkoutErgs(s_skiAndRow, [new FakeErgConnection(MachineType.SkiErg), null!]));
    }

    [Fact]
    public void For_ReturnsTheConnectionOfEachMachine()
    {
        FakeErgConnection ski = new(MachineType.SkiErg);
        FakeErgConnection row = new(MachineType.RowErg);

        WorkoutErgs ergs = new(s_skiAndRow, [row, ski]);

        Assert.Same(ski, ergs.For(MachineType.SkiErg));
        Assert.Same(row, ergs.For(MachineType.RowErg));
    }

    [Fact]
    public void For_WithMachineOutsideTheWorkout_Throws()
    {
        WorkoutErgs ergs = new(s_skiAndRow, [new FakeErgConnection(MachineType.SkiErg), new FakeErgConnection(MachineType.RowErg)]);

        Assert.Throws<ArgumentOutOfRangeException>(() => ergs.For(MachineType.BikeErg));
    }

    private static WorkoutSegment Segment(MachineType machine)
    {
        return new WorkoutSegment(machine, new DistanceTarget(Distance.FromMeters(500)));
    }
}
