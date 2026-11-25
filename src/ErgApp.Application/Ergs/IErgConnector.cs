using ErgApp.Domain.Machines;

namespace ErgApp.Application.Ergs;

public interface IErgConnector
{
    Task<IErgConnection> ConnectAsync(DiscoveredErg erg, MachineType? expectedMachine, CancellationToken cancellationToken);
}
