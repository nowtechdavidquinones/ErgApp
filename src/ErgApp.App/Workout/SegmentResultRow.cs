using System.Globalization;

using ErgApp.App.Resources.Strings;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;

namespace ErgApp.App.Workout;

/// <summary>One segment of a finished workout as the result viewer shows it: its figures and, when the monitor
/// closed splits, a table with one row per split.</summary>
public sealed class SegmentResultRow
{
    private SegmentResultRow(string title, string figures, string details, IReadOnlyList<SplitRow> splits, string paceReport = "")
    {
        Title = title;
        Figures = figures;
        Details = details;
        Splits = splits;
        PaceReport = paceReport;
    }

    /// <summary>The target pace against how it went: the average and how much of the time was on pace.</summary>
    public string PaceReport { get; }

    public bool HasPaceReport => PaceReport.Length > 0;

    public string Title { get; }

    public string Figures { get; }

    public string Details { get; }

    public bool HasDetails => Details.Length > 0;

    public IReadOnlyList<SplitRow> Splits { get; }

    public bool HasSplits => Splits.Count > 0;

    public bool HasHeartRate => Splits.Any(split => split.HasHeartRate);

    public static SegmentResultRow For(SegmentResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        SegmentMeasurement measurement = result.Measurement;
        string title = WorkoutFormat.Segment(result.Segment) + (result.IsPartial ? AppResources.CutSuffix : string.Empty);
        if (result.Segment.IsManual || result.Machine is not MachineType machine)
        {
            return new SegmentResultRow(title, WorkoutFormat.Time(measurement.ElapsedTime), string.Empty, []);
        }

        string figures = Localized.Format(
            AppResources.ResultFigures,
            measurement.Distance.Meters,
            WorkoutFormat.Time(measurement.ElapsedTime),
            WorkoutFormat.Pace(result.AveragePace),
            measurement.AverageStrokeRate,
            measurement.AverageWatts);
        return new SegmentResultRow(title, figures, WorkoutFormat.Details(measurement), SplitRow.ForAll(measurement.Splits, machine), PaceReportOf(result));
    }

    private static string PaceReportOf(SegmentResult result)
    {
        if (result.PaceBand is not Domain.Workouts.PaceBand band || result.AveragePace is not Pace average)
        {
            return string.Empty;
        }

        string target = WorkoutFormat.PaceText(band.Target);
        string gap = (average.Time - band.Target).TotalSeconds.ToString("+0.0;-0.0;0.0", CultureInfo.CurrentCulture);
        return result.ShareOnPace is double share
            ? Localized.Format(AppResources.PaceReportWithShare, target, (int)band.Margin.TotalSeconds, WorkoutFormat.PaceText(average.Time), gap, Math.Round(share * 100))
            : Localized.Format(AppResources.PaceReport, target, (int)band.Margin.TotalSeconds, WorkoutFormat.PaceText(average.Time), gap);
    }
}

/// <summary>One split in the table, with a bar that grows the faster the split was against the others.</summary>
public sealed class SplitRow
{
    private const double SlowestBar = 0.3;

    private SplitRow(SplitMeasurement split, Pace? pace, double bar, bool isFastest)
    {
        Number = split.Number.ToString(CultureInfo.CurrentCulture);
        Time = WorkoutFormat.Time(split.ElapsedTime);
        Meters = split.Distance.Meters.ToString(CultureInfo.CurrentCulture);
        Pace = WorkoutFormat.PaceTime(pace);
        StrokeRate = Optional(split.AverageStrokeRate);
        Watts = Optional(split.AverageWatts);
        HeartRate = Optional(split.HeartRate);
        HasHeartRate = split.HeartRate is not null;
        Bar = bar;
        IsFastest = isFastest;
    }

    public string Number { get; }

    public string Time { get; }

    public string Meters { get; }

    public string Pace { get; }

    public string StrokeRate { get; }

    public string Watts { get; }

    public string HeartRate { get; }

    public bool HasHeartRate { get; }

    /// <summary>From <see cref="SlowestBar"/> for the slowest split to 1 for the fastest.</summary>
    public double Bar { get; }

    public bool IsFastest { get; }

    internal static IReadOnlyList<SplitRow> ForAll(IReadOnlyList<SplitMeasurement> splits, MachineType machine)
    {
        List<(SplitMeasurement Split, Pace? Pace)> paced = [.. splits.Select(split => (split, split.PaceOn(machine)))];
        List<TimeSpan> times = [.. paced.Where(item => item.Pace is not null).Select(item => item.Pace!.Value.Time)];
        TimeSpan fastest = times.Count > 0 ? times.Min() : TimeSpan.Zero;
        TimeSpan slowest = times.Count > 0 ? times.Max() : TimeSpan.Zero;
        double spread = (slowest - fastest).TotalSeconds;
        return [.. paced.Select(item => new SplitRow(item.Split, item.Pace, BarFor(item.Pace, slowest, spread), times.Count > 1 && spread > 0 && item.Pace?.Time == fastest))];
    }

    private static double BarFor(Pace? pace, TimeSpan slowest, double spread)
    {
        if (pace is not Pace value)
        {
            return 0;
        }

        return spread <= 0 ? 1 : SlowestBar + ((1 - SlowestBar) * (slowest - value.Time).TotalSeconds / spread);
    }

    private static string Optional(int? value) => value?.ToString(CultureInfo.CurrentCulture) ?? "--";
}
