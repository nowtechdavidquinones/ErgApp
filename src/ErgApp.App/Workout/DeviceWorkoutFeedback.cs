using Microsoft.Extensions.Logging;

namespace ErgApp.App.Workout;

public sealed partial class DeviceWorkoutFeedback(IVibration vibration, IDeviceDisplay display, ILogger<DeviceWorkoutFeedback> logger) : IWorkoutFeedback
{
    private static readonly TimeSpan s_segmentBuzz = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan s_readyBuzz = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan s_endBuzz = TimeSpan.FromMilliseconds(700);
    private static readonly TimeSpan s_countdownBuzz = TimeSpan.FromMilliseconds(80);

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

    public void MachineReady() => _ = BuzzAsync(s_readyBuzz, times: 2);

    public void OffTarget() => _ = BuzzAsync(s_countdownBuzz, times: 3);

    public void Confirm() => Vibrate(s_countdownBuzz);

    public void CountdownStep()
    {
        WorkoutSound.PlayCountdownStep(logger);
        Vibrate(s_countdownBuzz);
    }

    public void Go()
    {
        WorkoutSound.PlayGo(logger);
        _ = BuzzAsync(s_readyBuzz, times: 2);
    }

    public void WorkoutEnded()
    {
        WorkoutSound.PlayEnd(logger);
        _ = BuzzAsync(s_endBuzz, times: 3);
    }

    private async Task BuzzAsync(TimeSpan duration, int times)
    {
        for (int buzz = 0; buzz < times; buzz++)
        {
            Vibrate(duration);
            await Task.Delay(duration + TimeSpan.FromMilliseconds(250));
        }
    }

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
