using CommunityToolkit.Mvvm.ComponentModel;

using ErgApp.Application.Cloud;

namespace ErgApp.App;

/// <summary>
/// Whether the management tab shows: for the coaches and managers of a box and for platform admins. It follows the
/// session (signing in, out, a role changed on the server) and lives as long as the app, so a shell rebuilt for a new
/// language binds to it again. It only decides what the app shows; the server checks every action.
/// </summary>
public sealed partial class ManagementAccess : ObservableObject
{
    private readonly BoxAdmin _admin;

    public ManagementAccess(CloudConnection cloud, BoxAdmin admin)
    {
        ArgumentNullException.ThrowIfNull(cloud);
        _admin = admin;
        cloud.SessionChanged += (_, _) => _ = RefreshAsync();
        _ = RefreshAsync();
    }

    [ObservableProperty]
    public partial bool IsShown { get; private set; }

    private async Task RefreshAsync()
    {
        try
        {
            bool shown = (await _admin.AccessAsync(CancellationToken.None)).Any;
            MainThread.BeginInvokeOnMainThread(() => IsShown = shown);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Without the session the tab stays as it was: training never depends on it.
            System.Diagnostics.Debug.WriteLine(exception);
        }
    }
}
