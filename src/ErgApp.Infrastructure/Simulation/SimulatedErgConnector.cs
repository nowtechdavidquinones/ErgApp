using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;

namespace ErgApp.Infrastructure.Simulation;

public sealed class SimulatedErgConnector(TimeProvider timeProvider) : IErgConnector
{
    public Task<IErgConnection> ConnectAsync(DiscoveredErg erg, MachineType? expectedMachine, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!SimulatedErgs.TryFind(erg, out MachineType? machine))
        {
            throw new InvalidOperationException($"{erg.SerialNumber} is not a simulated machine.");
        }

        return Task.FromResult<IErgConnection>(new SimulatedErgConnection(erg.SerialNumber, machine.Value, timeProvider));
    }
}
