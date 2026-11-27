using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;

namespace ErgApp.App.Platforms.Android;

/// <summary>
/// Runs while a workout is in progress so Android keeps the app alive with the screen locked: a fixed notification, the
/// connected-device type the Bluetooth links need, and a partial wake lock so the clocks keep ticking with the screen off.
/// </summary>
[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeConnectedDevice)]
public sealed class WorkoutForegroundService : Service
{
    private const string ChannelId = "workout";
    private const int NotificationId = 3;
    private PowerManager.WakeLock? _wakeLock;

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        Notification notification = BuildNotification();
        if (OperatingSystem.IsAndroidVersionAtLeast(29))
        {
            StartForeground(NotificationId, notification, ForegroundService.TypeConnectedDevice);
        }
        else
        {
            StartForeground(NotificationId, notification);
        }

        if (_wakeLock is null && GetSystemService(PowerService) is PowerManager power)
        {
            _wakeLock = power.NewWakeLock(WakeLockFlags.Partial, "Thre3ways:workout");
            _wakeLock?.Acquire();
        }

        return StartCommandResult.NotSticky;
    }

    public override void OnDestroy()
    {
        if (_wakeLock?.IsHeld == true)
        {
            _wakeLock.Release();
        }

        _wakeLock = null;
        base.OnDestroy();
    }

    private Notification BuildNotification()
    {
        string title = global::ErgApp.App.Resources.Strings.AppResources.WorkoutRunningTitle;
        string text = global::ErgApp.App.Resources.Strings.AppResources.WorkoutRunningText;
        Intent? open = PackageManager?.GetLaunchIntentForPackage(PackageName ?? string.Empty);
        PendingIntent? tap = open is null ? null : PendingIntent.GetActivity(this, 0, open, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            NotificationChannel channel = new(ChannelId, title, NotificationImportance.Low);
            ((NotificationManager?)GetSystemService(NotificationService))?.CreateNotificationChannel(channel);
            return new Notification.Builder(this, ChannelId)
                .SetContentTitle(title)
                .SetContentText(text)
                .SetSmallIcon(global::Android.Resource.Drawable.StatSysDataBluetooth)
                .SetOngoing(true)
                .SetContentIntent(tap)
                .Build();
        }

#pragma warning disable CA1422 // Before Android 8 there are no channels.
        return new Notification.Builder(this)
            .SetContentTitle(title)
            .SetContentText(text)
            .SetSmallIcon(global::Android.Resource.Drawable.StatSysDataBluetooth)
            .SetOngoing(true)
            .SetContentIntent(tap)
            .Build();
#pragma warning restore CA1422
    }
}
