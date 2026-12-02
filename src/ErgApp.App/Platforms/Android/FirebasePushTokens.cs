using Android.Content;
using Android.Gms.Extensions;

using ErgApp.Application.Cloud;

using Firebase;
using Firebase.Messaging;

namespace ErgApp.App.Platforms.Android;

/// <summary>
/// This phone's Firebase token. A build made without the project's google-services.json has no Firebase, so there is
/// no token and the notices wait for the app, as before.
/// </summary>
public sealed class FirebasePushTokens : IPushTokens
{
    public string Platform => "android";

    public event EventHandler? Renewed;

    public async Task<string?> TokenAsync(CancellationToken cancellationToken)
    {
        Context context = global::Android.App.Application.Context;
        FirebaseApp? app = FirebaseApp.GetApps(context).FirstOrDefault() ?? FirebaseApp.InitializeApp(context);
        if (app is null)
        {
            return null;
        }

        // getToken is Firebase's way to read the token; the binding marks it "deprecated" with no replacement.
#pragma warning disable CS0618
        Java.Lang.Object? token = await FirebaseMessaging.Instance.GetToken().AsAsync<Java.Lang.Object>().WaitAsync(cancellationToken);
#pragma warning restore CS0618
        string? text = token?.ToString();
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    /// <summary>Firebase handed a new token: the server has to know it.</summary>
    internal void TellRenewed() => Renewed?.Invoke(this, EventArgs.Empty);
}
