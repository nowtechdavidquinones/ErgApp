using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;
using ErgApp.Infrastructure.Bluetooth;
using ErgApp.Infrastructure.Simulation;

using Microsoft.Extensions.Logging.Abstractions;

using NSubstitute;

using Plugin.BLE.Abstractions.Contracts;

namespace ErgApp.Infrastructure.Tests.Simulation;

public sealed class SwitchableErgsTests
{
    private readonly IAdapter _adapter = Substitute.For<IAdapter>();
    private readonly ISimulationSwitch _simulation = Substitute.For<ISimulationSwitch>();

    [Fact]
    public async Task ScanAsync_WhileSimulating_FindsOnlySimulatedMachinesWithoutTouchingBluetooth()
    {
        _simulation.IsSimulating.Returns(true);
        SwitchableErgScanner scanner = new(new Pm5ErgScanner(_adapter), new SimulatedErgScanner(TimeProvider.System), _simulation);
        List<DiscoveredErg> found = [];

        await foreach (DiscoveredErg erg in scanner.ScanAsync(CancellationToken.None))
        {
            found.Add(erg);
        }

        Assert.Equal(SimulatedErgs.All, found);
        await _adapter.DidNotReceive().StartScanningForDevicesAsync(Arg.Any<Guid[]>(), Arg.Any<Func<IDevice, bool>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ConnectAsync_ASimulatedMachine_ConnectsWithoutBluetooth()
    {
        SwitchableErgConnector connector = new(
            new Pm5ErgConnector(_adapter, Pm5ReconnectionOptions.Default, TimeProvider.System, NullLoggerFactory.Instance),
            new SimulatedErgConnector(TimeProvider.System));

        await using IErgConnection connection = await connector.ConnectAsync(SimulatedErgs.All[0], null, CancellationToken.None);

        Assert.Equal(MachineType.RowErg, connection.Machine);
        await _adapter.DidNotReceive().ConnectToDeviceAsync(Arg.Any<IDevice>(), Arg.Any<Plugin.BLE.Abstractions.ConnectParameters>(), Arg.Any<CancellationToken>());
    }
}
