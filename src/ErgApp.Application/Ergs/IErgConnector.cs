namespace ErgApp.Application.Ergs;

public interface IErgConnector
{
    Task<IErgConnection> ConnectAsync(DiscoveredErg erg, CancellationToken cancellationToken);
}
