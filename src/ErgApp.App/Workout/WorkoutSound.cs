using Microsoft.Extensions.Logging;

namespace ErgApp.App.Workout;

/// <summary>The workout sounds, with each platform's own tones so no audio file is needed.</summary>
internal static partial class WorkoutSound
{
    public static void PlayEnd(ILogger logger)
    {
        try
        {
#if ANDROID
            PlayTone(Android.Media.Tone.CdmaAlertCallGuard, 1500);
#elif IOS || MACCATALYST
            AudioToolbox.SystemSound.Vibrate.PlaySystemSound();
            new AudioToolbox.SystemSound(1005).PlaySystemSound();
#endif
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogSoundUnavailable(logger, "end", exception);
        }
    }

    public static void PlayCountdownStep(ILogger logger)
    {
        try
        {
#if ANDROID
            PlayTone(Android.Media.Tone.PropBeep, 150);
#elif IOS || MACCATALYST
            new AudioToolbox.SystemSound(1057).PlaySystemSound();
#endif
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogSoundUnavailable(logger, "countdown", exception);
        }
    }

    public static void PlayGo(ILogger logger)
    {
        try
        {
#if ANDROID
            PlayTone(Android.Media.Tone.CdmaHighL, 600);
#elif IOS || MACCATALYST
            new AudioToolbox.SystemSound(1005).PlaySystemSound();
#endif
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogSoundUnavailable(logger, "go", exception);
        }
    }

#if ANDROID
    /// <summary>The tone generator is released once the tone is over, so no player is left behind.</summary>
    private static void PlayTone(Android.Media.Tone tone, int milliseconds)
    {
        Android.Media.ToneGenerator generator = new(Android.Media.Stream.Alarm, 100);
        generator.StartTone(tone, milliseconds);
        _ = Task.Delay(milliseconds + 200).ContinueWith(_ => generator.Release(), TaskScheduler.Default);
    }
#endif

    [LoggerMessage(Level = LogLevel.Warning, Message = "The {Sound} sound could not be played.")]
    private static partial void LogSoundUnavailable(ILogger logger, string sound, Exception exception);
}
