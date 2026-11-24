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
    public async Task Constructor_WithMissingMachine_Throws()
    {
        await using FakeErgConnection ski = new(MachineType.SkiErg);

        Assert.Throws<ArgumentException>(() => new WorkoutErgs(s_skiAndRow, [ski]));
    }

    [Fact]
    public async Task Constructor_WithTwoConnectionsForTheSameMachine_Throws()
    {
        await using FakeErgConnection ski = new(MachineType.SkiErg);
        await using FakeErgConnection firstRow = new(MachineType.RowErg, serialNumber: "430000001");
        await using FakeErgConnection secondRow = new(MachineType.RowErg, serialNumber: "430000002");

        Assert.Throws<ArgumentException>(() => new WorkoutErgs(s_skiAndRow, [ski, firstRow, secondRow]));
    }

    [Fact]
    public async Task Constructor_WithMachineTheWorkoutDoesNotUse_Throws()
    {
        await using FakeErgConnection ski = new(MachineType.SkiErg);
        await using FakeErgConnection row = new(MachineType.RowErg);
        await using FakeErgConnection bike = new(MachineType.BikeErg);

        Assert.Throws<ArgumentException>(() => new WorkoutErgs(s_skiAndRow, [ski, row, bike]));
    }

    [Fact]
    public async Task Constructor_WithNullConnection_Throws()
    {
        await using FakeErgConnection ski = new(MachineType.SkiErg);

        Assert.Throws<ArgumentException>(() => new WorkoutErgs(s_skiAndRow, [ski, null!]));
    }

    [Fact]
    public async Task For_ReturnsTheConnectionOfEachMachine()
    {
        await using FakeErgConnection ski = new(MachineType.SkiErg);
        await using FakeErgConnection row = new(MachineType.RowErg);

        WorkoutErgs ergs = new(s_skiAndRow, [row, ski]);

        Assert.Same(ski, ergs.For(MachineType.SkiErg));
        Assert.Same(row, ergs.For(MachineType.RowErg));
    }

    [Fact]
    public async Task For_WithMachineOutsideTheWorkout_Throws()
    {
        await using FakeErgConnection ski = new(MachineType.SkiErg);
        await using FakeErgConnection row = new(MachineType.RowErg);
        WorkoutErgs ergs = new(s_skiAndRow, [ski, row]);

        Assert.Throws<ArgumentOutOfRangeException>(() => ergs.For(MachineType.BikeErg));
    }

    private static WorkoutSegment Segment(MachineType machine)
    {
        return new WorkoutSegment(machine, new DistanceTarget(Distance.FromMeters(500)));
    }
}
