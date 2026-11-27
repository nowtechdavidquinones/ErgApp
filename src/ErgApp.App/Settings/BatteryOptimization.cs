using Microsoft.Extensions.Logging;

namespace ErgApp.App.Settings;

public sealed partial class BatteryOptimization(ILogger<BatteryOptimization> logger) : IBatteryOptimization
{
#if ANDROID
    /// <summary>Android saves battery this way from version 6 (API 23).</summary>
    public bool IsSupported => OperatingSystem.IsAndroidVersionAtLeast(23);

    public bool IsRestricted
    {
        get
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(23))
            {
                return false;
            }

            Android.Content.Context context = Android.App.Application.Context;
            return context.GetSystemService(Android.Content.Context.PowerService) is Android.OS.PowerManager power
                && !power.IsIgnoringBatteryOptimizations(context.PackageName);
        }
    }

    /// <summary>The list of apps and their battery use: it needs no special permission, unlike asking for an exemption directly.</summary>
    public void OpenSettings()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(23))
        {
            return;
        }

        try
        {
            Android.Content.Intent intent = new(Android.Provider.Settings.ActionIgnoreBatteryOptimizationSettings);
            intent.AddFlags(Android.Content.ActivityFlags.NewTask);
            Android.App.Application.Context.StartActivity(intent);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogCannotOpen(logger, exception);
        }
    }
#else
    public bool IsSupported => false;

    public bool IsRestricted => false;

    public void OpenSettings()
    {
        LogCannotOpen(logger, null);
    }
#endif

    [LoggerMessage(Level = LogLevel.Warning, Message = "The battery settings could not be opened.")]
    private static partial void LogCannotOpen(ILogger logger, Exception? exception);
}
