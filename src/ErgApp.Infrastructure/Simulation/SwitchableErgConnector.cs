using ErgApp.Application.Ergs;
using ErgApp.Infrastructure.Bluetooth;

namespace ErgApp.Infrastructure.Simulation;

public sealed class SwitchableErgConnector(Pm5ErgConnector pm5Connector, SimulatedErgConnector simulatedConnector) : IErgConnector
{
    public Task<IErgConnection> ConnectAsync(DiscoveredErg erg, CancellationToken cancellationToken)
    {
        return SimulatedErgs.TryFind(erg, out _)
            ? simulatedConnector.ConnectAsync(erg, cancellationToken)
            : pm5Connector.ConnectAsync(erg, cancellationToken);
    }
}
