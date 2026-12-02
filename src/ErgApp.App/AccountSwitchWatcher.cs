using ErgApp.Application.Cloud;

namespace ErgApp.App;

/// <summary>
/// Who is signed in. When that changes (signing out, or in as somebody else on the same phone), <see cref="Changed"/>
/// fires so nothing the previous person had open (a WOD, the box's management, a ranking) stays on screen. Renewing
/// tokens or refreshing the same account changes nothing.
/// </summary>
public sealed class AccountSwitchWatcher : IDisposable
{
    private readonly CloudConnection _cloud;
    private readonly Task<Guid?> _first;
    private readonly SemaphoreSlim _checking = new(1, 1);
    private Guid? _signedIn;
    private bool _known;

    public AccountSwitchWatcher(CloudConnection cloud)
    {
        ArgumentNullException.ThrowIfNull(cloud);
        _cloud = cloud;
        _first = WhoAsync();
        cloud.SessionChanged += (_, _) => _ = CheckAsync();
    }

    /// <summary>Somebody else (or nobody) is signed in now. Raised on any thread.</summary>
    public event EventHandler? Changed;

    public void Dispose() => _checking.Dispose();

    private async Task CheckAsync()
    {
        await _checking.WaitAsync();
        try
        {
            if (!_known)
            {
                _signedIn = await _first;
                _known = true;
            }

            Guid? now = await WhoAsync();
            if (now != _signedIn)
            {
                _signedIn = now;
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            System.Diagnostics.Debug.WriteLine(exception);
        }
        finally
        {
            _checking.Release();
        }
    }

    private async Task<Guid?> WhoAsync() => (await _cloud.CurrentAsync(CancellationToken.None))?.Account?.UserId;
}
