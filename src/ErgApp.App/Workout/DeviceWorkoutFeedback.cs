using Microsoft.Extensions.Logging;

namespace ErgApp.App.Workout;

public sealed partial class DeviceWorkoutFeedback(IVibration vibration, IDeviceDisplay display, ILogger<DeviceWorkoutFeedback> logger) : IWorkoutFeedback
{
    private static readonly TimeSpan s_segmentBuzz = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan s_endBuzz = TimeSpan.FromMilliseconds(1000);

    public void KeepScreenOn(bool keepOn)
    {
        try
        {
            display.KeepScreenOn = keepOn;
        }
        catch (Exception exception) when (exception is FeatureNotSupportedException or InvalidOperationException)
        {
            LogFeatureUnavailable(logger, "keep the screen on", exception);
        }
    }

    public void SegmentStarted() => Vibrate(s_segmentBuzz);

    public void WorkoutEnded() => Vibrate(s_endBuzz);

    private void Vibrate(TimeSpan duration)
    {
        try
        {
            vibration.Vibrate(duration);
        }
        catch (Exception exception) when (exception is FeatureNotSupportedException or PermissionException or InvalidOperationException)
        {
            LogFeatureUnavailable(logger, "vibrate", exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "This phone cannot {Feature}.")]
    private static partial void LogFeatureUnavailable(ILogger logger, string feature, Exception exception);
}
