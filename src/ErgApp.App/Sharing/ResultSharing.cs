using System.Globalization;

using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

using Microsoft.Extensions.Logging;

namespace ErgApp.App.Sharing;

/// <summary>Draws the result card into a file the share sheet can take; empty where the platform cannot draw it.</summary>
public interface IResultCardRenderer
{
    Task<string?> RenderAsync(ResultCardContent content, CancellationToken cancellationToken);
}

/// <summary>
/// Sharing a result outside the app (WhatsApp, Instagram…): as an image card, or as text if the card cannot be drawn.
/// Nothing leaves the phone without the person choosing where in the share sheet.
/// </summary>
public sealed partial class ResultSharing(IShare share, IResultCardRenderer renderer, ILogger<ResultSharing> logger)
{
    public async Task ShareAsync(CompletedWorkout workout, CancellationToken cancellationToken)
    {
        ResultCardContent content = ContentOf(workout);
        string? card = null;
        try
        {
            card = await renderer.RenderAsync(content, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            LogCardFailed(logger, exception);
        }

        if (card is not null)
        {
            await share.RequestAsync(new ShareFileRequest { Title = content.Title, File = new ShareFile(card, "image/png") });
            return;
        }

        await share.RequestAsync(new ShareTextRequest { Title = content.Title, Text = content.AsText() });
    }

    public static ResultCardContent ContentOf(CompletedWorkout workout)
    {
        ArgumentNullException.ThrowIfNull(workout);
        WorkoutScore score = workout.Score;
        string kicker = workout.Wod is { } wod ? $"WOD · {wod.Title}"
            : workout.Contest is { } contest ? Localized.Format(AppResources.HistoryForContest, contest.Title)
            : workout.IsManualEntry ? AppResources.ShareManual
            : AppResources.ShareKicker;
        string headline = score.IsFinished && WorkoutFormat.IsScoredByWork(workout.Plan)
            ? $"{workout.TotalDistance.Meters.ToString("N0", CultureInfo.CurrentCulture)} m"
            : score.IsFinished ? WorkoutFormat.Time(score.Time)
            : workout.Plan.IsAmrap ? Localized.Format(AppResources.HeadlineAmrap, score.CompletedRounds, score.CompletedSegmentsInRound)
            : Localized.Format(AppResources.HeadlineSegments, score.CompletedSegments);
        string detail = string.Join(
            " · ",
            new[]
            {
                workout.Plan.IsIntervals ? Localized.Format(AppResources.DetailWork, WorkoutFormat.Time(workout.TotalTime)) : string.Empty,
                $"{workout.TotalDistance.Meters.ToString("N0", CultureInfo.CurrentCulture)} m",
                $"{workout.TotalCalories} cal",
            }.Where(part => part.Length > 0));
        List<string> lines = [.. workout.SummarizeByMachine().Select(machine =>
            $"{machine.Machine} · {machine.Distance.Meters.ToString("N0", CultureInfo.CurrentCulture)} m · {WorkoutFormat.Pace(machine.AveragePace)} · {machine.AverageWatts:0} W")];
        string footer = workout.StartedAt.ToLocalTime().ToString("d MMM yyyy · HH:mm", CultureInfo.CurrentCulture);
        return new ResultCardContent(kicker, workout.Plan.Name, headline, detail, lines, footer);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The result card could not be drawn; the result is shared as text.")]
    private static partial void LogCardFailed(ILogger logger, Exception exception);
}

/// <summary>Draws the card with the platform's bitmap export (Android and iOS).</summary>
public sealed class ResultCardRenderer(IFileSystem fileSystem) : IResultCardRenderer
{
    public Task<string?> RenderAsync(ResultCardContent content, CancellationToken cancellationToken)
    {
#if ANDROID || IOS || MACCATALYST
        using Microsoft.Maui.Graphics.BitmapExportContext context = new Microsoft.Maui.Graphics.Platform.PlatformBitmapExportService().CreateContext(ResultCard.Width, ResultCard.Height, 1);
        new ResultCard(content).Draw(context.Canvas, new Microsoft.Maui.Graphics.RectF(0, 0, ResultCard.Width, ResultCard.Height));
        string path = Path.Combine(fileSystem.CacheDirectory, "splitbox-resultado.png");
        using (FileStream file = File.Create(path))
        {
            context.WriteToStream(file);
        }

        return Task.FromResult<string?>(path);
#else
        _ = content;
        _ = fileSystem;
        return Task.FromResult<string?>(null);
#endif
    }
}
