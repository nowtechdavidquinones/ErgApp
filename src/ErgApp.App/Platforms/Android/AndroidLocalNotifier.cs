using Android.App;
using Android.Content;

using ErgApp.App.Notices;

namespace ErgApp.App.Platforms.Android;

/// <summary>The inbox's notices as Android notifications, on their own channel so the athlete can silence them in the phone's settings.</summary>
public sealed class AndroidLocalNotifier : ILocalNotifier
{
    /// <summary>The server's pushes use the same channel, so one switch in the phone's settings silences both.</summary>
    public const string ChannelId = "notices";

    /// <summary>Made when the app starts, so a push that arrives with the app closed already finds its channel.</summary>
    public static void EnsureChannel(Context context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (OperatingSystem.IsAndroidVersionAtLeast(26) && context.GetSystemService(Context.NotificationService) is NotificationManager manager)
        {
            manager.CreateNotificationChannel(new NotificationChannel(ChannelId, global::ErgApp.App.Resources.Strings.AppResources.NoticesTitle, NotificationImportance.Default));
        }
    }

    public async Task<bool> AskAsync()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            return true;
        }

        PermissionStatus status = await MainThread.InvokeOnMainThreadAsync(() => Permissions.CheckStatusAsync<Permissions.PostNotifications>());
        if (status != PermissionStatus.Granted)
        {
            status = await MainThread.InvokeOnMainThreadAsync(() => Permissions.RequestAsync<Permissions.PostNotifications>());
        }

        return status == PermissionStatus.Granted;
    }

    public void Show(int id, string title, string text)
    {
        Context context = global::Android.App.Application.Context;
        if (context.GetSystemService(Context.NotificationService) is not NotificationManager manager)
        {
            return;
        }

        Intent? open = context.PackageManager?.GetLaunchIntentForPackage(context.PackageName ?? string.Empty);
        PendingIntent? tap = open is null ? null : PendingIntent.GetActivity(context, 0, open, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        Notification notification;
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            manager.CreateNotificationChannel(new NotificationChannel(ChannelId, global::ErgApp.App.Resources.Strings.AppResources.NoticesTitle, NotificationImportance.Default));
            notification = new Notification.Builder(context, ChannelId)
                .SetContentTitle(title)
                .SetContentText(text)
                .SetStyle(new Notification.BigTextStyle().BigText(text))
                .SetSmallIcon(global::Android.Resource.Drawable.StatNotifyChat)
                .SetAutoCancel(true)
                .SetContentIntent(tap)
                .Build();
        }
        else
        {
#pragma warning disable CA1422 // Before Android 8 there are no channels.
            notification = new Notification.Builder(context)
                .SetContentTitle(title)
                .SetContentText(text)
                .SetSmallIcon(global::Android.Resource.Drawable.StatNotifyChat)
                .SetAutoCancel(true)
                .SetContentIntent(tap)
                .Build();
#pragma warning restore CA1422
        }

        manager.Notify(ChannelId, id, notification);
    }
}
