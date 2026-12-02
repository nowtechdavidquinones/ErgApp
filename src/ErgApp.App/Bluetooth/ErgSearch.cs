using ErgApp.App.Resources.Strings;
using ErgApp.Application.Ergs;

namespace ErgApp.App.Bluetooth;

/// <summary>
/// The search for PM5 monitors every screen that connects to one does the same way: Bluetooth checked first, then a
/// few seconds of looking, each monitor added to the list the page shows as it turns up.
/// </summary>
public sealed class ErgSearch(IErgScanner scanner, IBluetoothReadiness readiness)
{
    public static readonly TimeSpan Duration = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Fills the list, saying «searching» meanwhile; gives back what stopped it (Bluetooth off, the search failing),
    /// or nothing when it ran its course, so each screen words the outcome its own way.
    /// </summary>
    public async Task<string?> SearchAsync(ICollection<DiscoveredErg> found, Action<string> showStatus)
    {
        ArgumentNullException.ThrowIfNull(found);
        ArgumentNullException.ThrowIfNull(showStatus);
        if (await readiness.FindProblemAsync() is string bluetoothProblem)
        {
            return bluetoothProblem;
        }

        found.Clear();
        showStatus(AppResources.Searching);
        using CancellationTokenSource searchTime = new(Duration);
        try
        {
            await foreach (DiscoveredErg erg in scanner.ScanAsync(searchTime.Token))
            {
                found.Add(erg);
            }
        }
        catch (OperationCanceledException) when (searchTime.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return Localized.Format(AppResources.SearchFailed, exception.Message);
        }

        return null;
    }
}
