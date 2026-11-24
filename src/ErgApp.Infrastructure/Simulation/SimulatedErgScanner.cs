using System.Runtime.CompilerServices;

using ErgApp.Application.Ergs;

namespace ErgApp.Infrastructure.Simulation;

public sealed class SimulatedErgScanner(TimeProvider timeProvider) : IErgScanner
{
    private static readonly TimeSpan s_discoveryDelay = TimeSpan.FromMilliseconds(300);

    public async IAsyncEnumerable<DiscoveredErg> ScanAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        foreach (DiscoveredErg erg in SimulatedErgs.All)
        {
            await Task.Delay(s_discoveryDelay, timeProvider, cancellationToken);
            yield return erg;
        }
    }
}
