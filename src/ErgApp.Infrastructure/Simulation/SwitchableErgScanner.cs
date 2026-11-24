using ErgApp.Application.Ergs;
using ErgApp.Infrastructure.Bluetooth;

namespace ErgApp.Infrastructure.Simulation;

public sealed class SwitchableErgScanner(Pm5ErgScanner pm5Scanner, SimulatedErgScanner simulatedScanner, ISimulationSwitch simulation) : IErgScanner
{
    public IAsyncEnumerable<DiscoveredErg> ScanAsync(CancellationToken cancellationToken)
    {
        return simulation.IsSimulating ? simulatedScanner.ScanAsync(cancellationToken) : pm5Scanner.ScanAsync(cancellationToken);
    }
}
