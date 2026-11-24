using ErgApp.Application.Ergs;
using ErgApp.Application.Tests.Fakes;
using ErgApp.Application.Workouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

using Microsoft.Extensions.Logging.Abstractions;

namespace ErgApp.Application.Tests.Workouts;

public sealed class WorkoutPreparerTests
{
    private static readonly WorkoutPlan s_skiAndRow = new(
        "Ski y remo",
        [Segment(MachineType.SkiErg), Segment(MachineType.RowErg)],
        TransitionTiming.Included);

    private static readonly DiscoveredErg s_skiDevice = new("device-ski", "430000001");
    private static readonly DiscoveredErg s_rowDevice = new("device-row", "430000002");

    private readonly FakeErgConnector _connector = new();

    [Fact]
    public async Task ConnectAsync_ConnectsEverySelectedErg()
    {
        await using FakeErgConnection ski = new(MachineType.SkiErg, serialNumber: s_skiDevice.SerialNumber);
        await using FakeErgConnection row = new(MachineType.RowErg, serialNumber: s_rowDevice.SerialNumber);
        _connector.WillConnect(s_skiDevice, ski);
        _connector.WillConnect(s_rowDevice, row);

        await using ConnectedErgs ergs = await Preparer().ConnectAsync(s_skiAndRow, Selection(s_skiDevice, s_rowDevice), CancellationToken.None);

        Assert.Equal([ski, row], ergs.Connections);
    }

    [Fact]
    public async Task ConnectAsync_WithMissingMachine_ThrowsBeforeConnecting()
    {
        Dictionary<MachineType, DiscoveredErg> selection = new() { [MachineType.SkiErg] = s_skiDevice };

        await Assert.ThrowsAsync<ArgumentException>(() => Preparer().ConnectAsync(s_skiAndRow, selection, CancellationToken.None));

        Assert.Equal(0, _connector.AttemptsFor(s_skiDevice));
    }

    [Fact]
    public async Task ConnectAsync_WithMachineTheWorkoutDoesNotUse_Throws()
    {
        Dictionary<MachineType, DiscoveredErg> selection = Selection(s_skiDevice, s_rowDevice);
        selection[MachineType.BikeErg] = new DiscoveredErg("device-bike", "430000003");

        await Assert.ThrowsAsync<ArgumentException>(() => Preparer().ConnectAsync(s_skiAndRow, selection, CancellationToken.None));
    }

    [Fact]
    public async Task ConnectAsync_WithTheSameErgForTwoMachines_Throws()
    {
        await Assert.ThrowsAsync<ArgumentException>(
            () => Preparer().ConnectAsync(s_skiAndRow, Selection(s_rowDevice, s_rowDevice), CancellationToken.None));
    }

    private WorkoutPreparer Preparer()
    {
        return new WorkoutPreparer(_connector, NullLogger<WorkoutPreparer>.Instance);
    }

    private static Dictionary<MachineType, DiscoveredErg> Selection(DiscoveredErg ski, DiscoveredErg row)
    {
        return new Dictionary<MachineType, DiscoveredErg>
        {
            [MachineType.SkiErg] = ski,
            [MachineType.RowErg] = row,
        };
    }

    private static WorkoutSegment Segment(MachineType machine)
    {
        return new WorkoutSegment(machine, new DistanceTarget(Distance.FromMeters(500)));
    }
}
