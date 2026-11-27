using Microsoft.Extensions.Logging;

namespace ErgApp.App.Workout;

/// <summary>
/// On Android, a foreground service with a fixed notification for the length of the workout: Android does not pause or close an app
/// that has one, so the links with the monitors and the clocks keep going with the screen locked. iOS keeps Bluetooth alive
/// through the bluetooth-central background mode instead, so there is nothing to start there.
/// </summary>
public sealed partial class WorkoutKeepAlive(ILogger<WorkoutKeepAlive> logger) : IWorkoutKeepAlive
{
    public void Hold()
    {
#if ANDROID
        try
        {
            _ = AskToShowTheNotificationAsync();
            Android.Content.Context context = Android.App.Application.Context;
            Android.Content.Intent intent = new(context, typeof(Platforms.Android.WorkoutForegroundService));
            if (OperatingSystem.IsAndroidVersionAtLeast(26))
            {
                context.StartForegroundService(intent);
            }
            else
            {
                context.StartService(intent);
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogCannotKeepAlive(logger, exception);
        }
#else
        LogNothingToStart(logger);
#endif
    }

    public void Release()
    {
#if ANDROID
        try
        {
            Android.Content.Context context = Android.App.Application.Context;
            context.StopService(new Android.Content.Intent(context, typeof(Platforms.Android.WorkoutForegroundService)));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogCannotKeepAlive(logger, exception);
        }
#endif
    }

#if ANDROID
    /// <summary>From Android 13 the notification needs permission; without it the service still runs, the notification just does not show.</summary>
    private static async Task AskToShowTheNotificationAsync()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            await MainThread.InvokeOnMainThreadAsync(() => Permissions.RequestAsync<Permissions.PostNotifications>());
        }
    }
#endif

    [LoggerMessage(Level = LogLevel.Warning, Message = "The workout could not be kept running in the background.")]
    private static partial void LogCannotKeepAlive(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Nothing to start to keep the workout running on this platform.")]
    private static partial void LogNothingToStart(ILogger logger);
}
