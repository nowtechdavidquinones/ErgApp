using System.Globalization;

using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout;
using ErgApp.Application.Export;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.History;

/// <summary>
/// The athlete's history as a spreadsheet: a line per segment done, with the workout it belongs to repeated on each
/// line so the sheet can be filtered and summed. Everything comes from the phone; nothing goes anywhere until the
/// athlete picks where in the share sheet.
/// </summary>
public static class HistoryCsv
{
    public static byte[] Of(IEnumerable<CompletedWorkout> workouts)
    {
        ArgumentNullException.ThrowIfNull(workouts);
        string[] header =
        [
            AppResources.CsvDate, AppResources.CsvWorkout, AppResources.CsvFor, AppResources.CsvScoring, AppResources.CsvTotalTime,
            AppResources.CsvTotalMeters, AppResources.CsvTotalCalories, AppResources.CsvSegment, AppResources.CsvActivity, AppResources.CsvTarget,
            AppResources.CsvTime, AppResources.CsvMeters, AppResources.CsvCalories, AppResources.CsvPace, AppResources.CsvWatts,
            AppResources.CsvRate, AppResources.CsvHeartRate, AppResources.CsvRepetitions, AppResources.CsvLoad, AppResources.CsvFlags,
        ];
        return CsvTable.ToFile(header, workouts.OrderBy(workout => workout.StartedAt).SelectMany(Lines));
    }

    private static IEnumerable<IReadOnlyList<string?>> Lines(CompletedWorkout workout)
    {
        string date = workout.StartedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        string? forWhat = workout.Wod?.Title ?? workout.Contest?.Title;
        string scoring = workout.Plan.Scoring switch
        {
            AmrapScoring => AppResources.ScoringAmrap,
            IntervalsScoring => AppResources.ScoringIntervals,
            _ => AppResources.ScoringForTime,
        };
        string flags = string.Join(" · ", new[]
        {
            workout.IsManualEntry ? AppResources.AdminFlagManual : null,
            workout.IsScaled ? AppResources.HistoryScaledTag : null,
            workout.IsHidden ? AppResources.HistoryHiddenTag : null,
            workout.IsInterrupted ? AppResources.WorkoutIncomplete : null,
            workout.BrokeRateCap ? AppResources.AdminFlagRateCap : null,
        }.OfType<string>());
        int number = 0;
        foreach (SegmentResult result in workout.Results)
        {
            number++;
            SegmentMeasurement measured = result.Measurement;
            bool onMachine = result.Machine is not null;
            yield return
            [
                date,
                workout.Plan.Name,
                forWhat,
                scoring,
                WorkoutFormat.Time(workout.TotalTime),
                Number(workout.TotalDistance.Meters),
                Number(workout.TotalCalories),
                Number(number),
                WorkoutFormat.Activity(result.Segment),
                WorkoutFormat.Target(result.Segment.Target),
                WorkoutFormat.Time(measured.ElapsedTime),
                onMachine ? Number(measured.Distance.Meters) : null,
                onMachine ? Number(measured.Calories) : null,
                onMachine ? WorkoutFormat.PaceTime(result.AveragePace) : null,
                onMachine ? Number(measured.AverageWatts) : null,
                onMachine ? Number(measured.AverageStrokeRate) : null,
                measured.AverageHeartRate is int beats ? Number(beats) : null,
                measured.Repetitions is int repetitions ? Number(repetitions) : null,
                result.Segment.LoadKilograms?.ToString("0.#", CultureInfo.CurrentCulture),
                result.IsPartial ? string.Join(" · ", new[] { AppResources.CsvPartial, flags }.Where(text => text.Length > 0)) : flags,
            ];
        }
    }

    private static string Number(int value) => value.ToString(CultureInfo.CurrentCulture);
}
