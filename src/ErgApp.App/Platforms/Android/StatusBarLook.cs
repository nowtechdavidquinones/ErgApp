using AndroidX.Core.View;

using Microsoft.Maui.Platform;

namespace ErgApp.App.Platforms.Android;

/// <summary>The bar with the clock and the battery follows the theme: white with dark icons in light, black with light icons in dark.</summary>
internal static class StatusBarLook
{
    public static void Apply(AppTheme theme)
    {
        if (Microsoft.Maui.ApplicationModel.Platform.CurrentActivity?.Window is not global::Android.Views.Window window)
        {
            return;
        }

        bool light = theme == AppTheme.Light;
        Color background = light ? Colors.White : Color.FromArgb("#0B0B0C");
#pragma warning disable CA1422 // The colour is ignored from Android 15 on, where the page draws behind the bar anyway.
        window.SetStatusBarColor(background.ToPlatform());
        window.SetNavigationBarColor(background.ToPlatform());
#pragma warning restore CA1422
        WindowInsetsControllerCompat bars = WindowCompat.GetInsetsController(window, window.DecorView);
        bars.AppearanceLightStatusBars = light;
        bars.AppearanceLightNavigationBars = light;
    }
}
