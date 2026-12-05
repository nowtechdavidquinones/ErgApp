using System.Globalization;

using ErgApp.App.Resources.Strings;
using ErgApp.App.Settings;
using ErgApp.Application.Workouts;
using ErgApp.Domain.Results;

using Microsoft.Extensions.Logging;

namespace ErgApp.App.Workout;

/// <summary>
/// The phone's voice during a workout, when the athlete turned it on: each segment's time, pace and watts as it ends,
/// the length of each rest as it starts, and the end. Nothing is said twice for the same segment or rest.
/// </summary>
/// <summary>Saying words out loud (the phone's text to speech).</summary>
public interface ISpeech
{
    Task SpeakAsync(string words);
}

public sealed partial class WorkoutVoice(ISpeech speech, IVoiceSettings settings, ILogger<WorkoutVoice> logger)
{
    private int _spokenSegments;
    private DateTimeOffset? _spokenRest;

    public void Reset()
    {
        _spokenSegments = 0;
        _spokenRest = null;
    }

    public void Follow(WorkoutProgress progress, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(progress);
        if (!settings.Speaks)
        {
            return;
        }

        List<string> words = [];
        if (progress.CompletedSegments > _spokenSegments && progress.LastResult is SegmentResult result)
        {
            _spokenSegments = progress.CompletedSegments;
            words.Add(SegmentWords(progress.CompletedSegments, result));
        }

        if (progress.RestEndsAt is DateTimeOffset restEnds && restEnds != _spokenRest && restEnds > now)
        {
            _spokenRest = restEnds;
            words.Add(Localized.Format(AppResources.VoiceRest, (int)Math.Round((restEnds - now).TotalSeconds)));
        }

        if (progress.IsFinished)
        {
            words.Add(AppResources.VoiceFinished);
        }

        if (words.Count > 0)
        {
            _ = SayAsync(string.Join(" ", words));
        }
    }

    private static string SegmentWords(int number, SegmentResult result)
    {
        string time = Spoken(result.Measurement.ElapsedTime);
        if (result.Segment.IsManual || result.AveragePace is not { } pace)
        {
            return Localized.Format(AppResources.VoiceSegmentShort, number, time);
        }

        return Localized.Format(AppResources.VoiceSegment, number, time, Spoken(pace.Time), result.Measurement.AverageWatts);
    }

    /// <summary>Minutes and seconds the way a voice reads them well: 1:44, never the tenths.</summary>
    private static string Spoken(TimeSpan time) =>
        time >= TimeSpan.FromHours(1)
            ? time.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
            : time.ToString(@"m\:ss", CultureInfo.InvariantCulture);

    private async Task SayAsync(string words)
    {
        try
        {
            await speech.SpeakAsync(words);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogCannotSpeak(logger, exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The phone could not speak.")]
    private static partial void LogCannotSpeak(ILogger logger, Exception exception);
}
