using ErgApp.Application.Ergs;
using ErgApp.Infrastructure.Bluetooth;
using ErgApp.Domain.Machines;

namespace ErgApp.Infrastructure.Simulation;

public sealed class SwitchableErgConnector(Pm5ErgConnector pm5Connector, SimulatedErgConnector simulatedConnector) : IErgConnector
{
    public Task<IErgConnection> ConnectAsync(DiscoveredErg erg, MachineType? expectedMachine, CancellationToken cancellationToken)
    {
        return SimulatedErgs.TryFind(erg, out _)
            ? simulatedConnector.ConnectAsync(erg, expectedMachine, cancellationToken)
            : pm5Connector.ConnectAsync(erg, expectedMachine, cancellationToken);
    }
}
