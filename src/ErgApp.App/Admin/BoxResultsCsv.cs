using System.Globalization;

using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout;
using ErgApp.Application.Cloud;
using ErgApp.Application.Export;

namespace ErgApp.App.Admin;

/// <summary>The box's results for its coaches as a spreadsheet: a line per result, with what is special about it.</summary>
public static class BoxResultsCsv
{
    public static byte[] Of(IEnumerable<CloudBoxResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);
        string[] header =
        [
            AppResources.CsvAthlete, AppResources.CsvDate, AppResources.CsvWorkout, AppResources.CsvTotalTime,
            AppResources.CsvTotalMeters, AppResources.CsvTotalCalories, AppResources.CsvFlags,
        ];
        return CsvTable.ToFile(header, results.OrderBy(result => result.StartedAt).Select(result => (IReadOnlyList<string?>)
        [
            result.DisplayName,
            result.StartedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            result.Name,
            WorkoutFormat.Time(result.TotalTime),
            result.TotalMeters.ToString(CultureInfo.CurrentCulture),
            result.TotalCalories.ToString(CultureInfo.CurrentCulture),
            string.Join(" · ", new[]
            {
                result.IsArchived ? AppResources.AdminFlagArchived : null,
                result.BrokeRateCap ? AppResources.AdminFlagRateCap : null,
                result.IsDisqualified ? AppResources.AdminFlagDisqualified : null,
                result.IsHidden ? AppResources.AdminFlagHidden : null,
                result.IsManual ? AppResources.AdminFlagManual : null,
            }.OfType<string>()),
        ]));
    }
}
