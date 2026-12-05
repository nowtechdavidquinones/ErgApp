using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Resources.Strings;
using ErgApp.Application.CompletedWorkouts;
using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;

namespace ErgApp.App.Workout;

/// <summary>One segment of a finished workout as the result viewer shows it: its figures, how the strokes went (with
/// the average shape of the pull), its watts and pulse second by second when the phone kept them and, when the monitor
/// closed splits, a table with one row per split.</summary>
public sealed partial class SegmentResultRow : ObservableObject
{
    private SegmentResultRow(string title, string figures, string details, IReadOnlyList<SplitRow> splits, string paceReport = "", StrokeTechnique? technique = null, WorkoutChart? chart = null)
    {
        Chart = chart is { HasData: true, HasLines: true } ? new WorkoutChartDrawing(chart) : null;
        Title = title;
        Figures = figures;
        Details = details;
        Splits = splits;
        PaceReport = paceReport;
        Technique = technique is null ? string.Empty : TechniqueText(technique) + PeakAndWorkText(technique);
        HasForceCurve = technique is { ForceCurve.Count: > 0 };
        ForceCurve = new ForceCurveDrawing(technique?.ForceCurve ?? []);
    }

    /// <summary>How the strokes went: drive length, average and peak force and the rhythm of drive and recovery.</summary>
    public string Technique { get; }

    public bool HasTechnique => Technique.Length > 0;

    /// <summary>The average shape of the pull, when the monitor sent its force curves.</summary>
    public ForceCurveDrawing ForceCurve { get; }

    public bool HasForceCurve { get; }

    /// <summary>The segment's own watts and pulse in time.</summary>
    public WorkoutChartDrawing? Chart { get; }

    public bool HasChart => Chart is not null;

    /// <summary>The target pace against how it went: the average and how much of the time was on pace.</summary>
    public string PaceReport { get; }

    public bool HasPaceReport => PaceReport.Length > 0;

    public string Title { get; }

    /// <summary>The four figures of a machine segment, side by side; empty for one done off the machines.</summary>
    public string Time { get; private init; } = string.Empty;

    public string Pace { get; private init; } = string.Empty;

    public string StrokeRate { get; private init; } = string.Empty;

    public string Watts { get; private init; } = string.Empty;

    public bool HasFigures => Time.Length > 0;

    public bool HasNoFigures => !HasFigures;

    /// <summary>Its chart, technique, splits and details, shown when the segment is opened.</summary>
    public bool HasMore => HasDetails || HasTechnique || HasForceCurve || HasChart || HasSplits;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Chevron))]
    public partial bool IsExpanded { get; set; }

    public string Chevron => IsExpanded ? "⌃" : "⌄";

    [RelayCommand]
    private void Toggle()
    {
        if (HasMore)
        {
            IsExpanded = !IsExpanded;
        }
    }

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
        return new SegmentResultRow(title, figures, WorkoutFormat.Details(measurement), SplitRow.ForAll(measurement.Splits, machine), PaceReportOf(result), measurement.Details.Technique, WorkoutChart.OfSegment(result))
        {
            Time = WorkoutFormat.Time(measurement.ElapsedTime),
            Pace = WorkoutFormat.PaceTime(result.AveragePace),
            StrokeRate = measurement.AverageStrokeRate > 0 ? measurement.AverageStrokeRate.ToString(CultureInfo.CurrentCulture) : "--",
            Watts = measurement.AverageWatts > 0 ? measurement.AverageWatts.ToString(CultureInfo.CurrentCulture) : "--",
        };
    }

    private static string TechniqueText(StrokeTechnique technique)
    {
        string length = technique.DriveLengthMeters.ToString("0.00", CultureInfo.CurrentCulture);
        string force = Math.Round(StrokeMetrics.Kilos(technique.AverageForceNewtons)).ToString(CultureInfo.CurrentCulture);
        string peak = Math.Round(StrokeMetrics.Kilos(technique.PeakForceNewtons)).ToString(CultureInfo.CurrentCulture);
        if (technique.RecoveryRatio is not double ratio)
        {
            return Localized.Format(AppResources.TechniqueLineShort, length, force, peak);
        }

        return Localized.Format(
            AppResources.TechniqueLine,
            length,
            force,
            peak,
            technique.DriveTime.TotalSeconds.ToString("0.00", CultureInfo.CurrentCulture),
            technique.RecoveryTime.TotalSeconds.ToString("0.00", CultureInfo.CurrentCulture),
            ratio.ToString("0.0", CultureInfo.CurrentCulture));
    }

    /// <summary>Where in the drive the force peaked (around 40–50 % is a connected pull) and the work of each stroke.</summary>
    private static string PeakAndWorkText(StrokeTechnique technique)
    {
        string work = Math.Round(technique.WorkJoules).ToString(CultureInfo.CurrentCulture);
        IReadOnlyList<double> curve = technique.ForceCurve;
        if (curve.Count < 2)
        {
            return technique.WorkJoules > 0 ? " · " + Localized.Format(AppResources.TechniqueWork, work) : string.Empty;
        }

        int peak = 0;
        for (int index = 1; index < curve.Count; index++)
        {
            if (curve[index] > curve[peak])
            {
                peak = index;
            }
        }

        int position = (int)Math.Round(100.0 * peak / (curve.Count - 1));
        return "\n" + Localized.Format(AppResources.TechniquePeakAndWork, position, work);
    }

    private static string PaceReportOf(SegmentResult result)
    {
        if (result.PowerBand is Domain.Workouts.PowerBand power)
        {
            return result.ShareOnPower is double onTarget
                ? Localized.Format(AppResources.PowerReportWithShare, power.Lowest, power.Highest, result.Measurement.AverageWatts, Math.Round(onTarget * 100))
                : Localized.Format(AppResources.PowerReport, power.Lowest, power.Highest, result.Measurement.AverageWatts);
        }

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
