namespace ErgApp.Application.Ergs;

public interface IErgScanner
{
    IAsyncEnumerable<DiscoveredErg> ScanAsync(CancellationToken cancellationToken);
}
