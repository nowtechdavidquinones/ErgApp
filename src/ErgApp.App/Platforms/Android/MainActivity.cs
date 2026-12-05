using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;

namespace ErgApp.App;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable], DataScheme = "splitbox", DataHost = "share")]
public class MainActivity : MauiAppCompatActivity
{
    /// <summary>Opened from a shared workout's link (splitbox://share/LETTERS, the button of its page).</summary>
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        ErgApp.App.Platforms.Android.StatusBarLook.Apply(Microsoft.Maui.Controls.Application.Current?.RequestedTheme ?? AppTheme.Dark);
        TakeLink(Intent);
    }

    /// <summary>Already open: the link arrives here instead.</summary>
    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        TakeLink(intent);
    }

    private static void TakeLink(Intent? intent)
    {
        if (intent?.Action == Intent.ActionView && intent.DataString is string data && Uri.TryCreate(data, UriKind.Absolute, out Uri? link))
        {
            ErgApp.App.Contests.SharedLinkInbox.Receive(link);
        }
    }
}
