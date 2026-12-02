using Android.App;

using ErgApp.App.Notices;
using ErgApp.Application.Cloud;

using Firebase.Messaging;

namespace ErgApp.App.Platforms.Android;

/// <summary>
/// Firebase's side in the app. With the app closed, Android shows the push by itself on the notices channel; with it
/// open, the push arrives here and is shown the same way, and the bell is refreshed. A new token goes to the server.
/// </summary>
[Service(Exported = false)]
[IntentFilter(["com.google.firebase.MESSAGING_EVENT"])]
public sealed class PushMessagingService : FirebaseMessagingService
{
    // onNewToken is how Firebase hands a new token; the binding marks it "deprecated" with no replacement.
#pragma warning disable CS0618, CS0672
    public override void OnNewToken(string token)
    {
        base.OnNewToken(token);
        (IPlatformApplication.Current?.Services.GetService<IPushTokens>() as FirebasePushTokens)?.TellRenewed();
    }
#pragma warning restore CS0618, CS0672

    public override void OnMessageReceived(RemoteMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        base.OnMessageReceived(message);
        IServiceProvider? services = IPlatformApplication.Current?.Services;
        if (services is null)
        {
            return;
        }

        RemoteMessage.Notification? shown = message.GetNotification();
        if (shown is not null && services.GetService<INoticeSettings>()?.ShowOnPhone == true && services.GetService<ILocalNotifier>() is ILocalNotifier notifier)
        {
            notifier.Show((shown.Tag ?? message.MessageId ?? string.Empty).GetHashCode(StringComparison.Ordinal), shown.Title ?? string.Empty, shown.Body ?? string.Empty);
        }

        services.GetService<NoticeWatcher>()?.Kick();
    }
}
