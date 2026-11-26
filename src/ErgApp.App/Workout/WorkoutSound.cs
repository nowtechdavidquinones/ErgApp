using Microsoft.Extensions.Logging;

namespace ErgApp.App.Workout;

/// <summary>The end-of-workout sound, with each platform's own tone so no audio file is needed.</summary>
internal static partial class WorkoutSound
{
    public static void PlayEnd(ILogger logger)
    {
        try
        {
#if ANDROID
            Android.Media.ToneGenerator tone = new(Android.Media.Stream.Alarm, 100);
            tone.StartTone(Android.Media.Tone.CdmaAlertCallGuard, 1500);
            _ = Task.Delay(1700).ContinueWith(_ => tone.Release(), TaskScheduler.Default);
#elif IOS || MACCATALYST
            AudioToolbox.SystemSound.Vibrate.PlaySystemSound();
            new AudioToolbox.SystemSound(1005).PlaySystemSound();
#endif
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogSoundUnavailable(logger, exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The end-of-workout sound could not be played.")]
    private static partial void LogSoundUnavailable(ILogger logger, Exception exception);
}
