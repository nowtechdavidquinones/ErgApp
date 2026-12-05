using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;

using ErgApp.App.Resources.Strings;
using ErgApp.Application.CompletedWorkouts;
using ErgApp.Domain.Results;

namespace ErgApp.App.Workout;

public sealed partial class WorkoutSummaryViewModel : ObservableObject
{
    public WorkoutSummaryViewModel()
    {
        Kicker = string.Empty;
        Headline = string.Empty;
        Detail = string.Empty;
    }

    [ObservableProperty]
    public partial bool HasResult { get; private set; }

    [ObservableProperty]
    public partial string Kicker { get; private set; }

    [ObservableProperty]
    public partial string Headline { get; private set; }

    [ObservableProperty]
    public partial string Detail { get; private set; }

    public ObservableCollection<string> Machines { get; } = [];

    public ObservableCollection<SegmentResultRow> Segments { get; } = [];

    /// <summary>Power and heart rate in time, segment by segment; drawn only when there is something to draw.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChart))]
    public partial WorkoutChartDrawing? Chart { get; private set; }

    public bool HasChart => Chart is not null;

    /// <summary>What the lines, marks and gaps of the chart are, in words under it.</summary>
    [ObservableProperty]
    public partial string ChartLegend { get; private set; } = string.Empty;

    /// <summary>A machine segment went above its cadence cap: out of the WOD's or contest's ranking.</summary>
    [ObservableProperty]
    public partial bool BrokeRateCap { get; private set; }

    /// <summary>It beat the athlete's best in a standard test (2000 m, 1 minute…).</summary>
    [ObservableProperty]
    public partial bool IsPersonalBest { get; set; }

    /// <summary>The workout shown, to share it.</summary>
    public CompletedWorkout? Workout { get; private set; }

    /// <summary>Time in each of the five heart rate zones, when the workout has pulse and the maximum is known.</summary>
    public ObservableCollection<HeartRateZoneRow> Zones { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasZones))]
    public partial string ZonesHint { get; private set; } = string.Empty;

    public bool HasZones => ZonesHint.Length > 0;

    public void Show(CompletedWorkout workout, int? maximumHeartRate = null)
    {
        ShowZones(workout, maximumHeartRate);
        ArgumentNullException.ThrowIfNull(workout);
        Workout = workout;
        IsPersonalBest = false;
        BrokeRateCap = workout.BrokeRateCap;
        WorkoutChart chart = WorkoutChart.Of(workout);
        Chart = chart.HasData ? new WorkoutChartDrawing(chart) : null;
        ChartLegend = chart.HasData ? LegendOf(chart) : string.Empty;
        WorkoutScore score = workout.Score;
        Kicker = workout.IsInterrupted ? AppResources.WorkoutIncomplete : score.IsFinished ? AppResources.WorkoutCompleted : AppResources.TimeCapReached;
        Headline = score.IsFinished && WorkoutFormat.IsScoredByWork(workout.Plan)
            ? Localized.Format(AppResources.HeadlineIntervals, workout.TotalDistance.Meters, workout.TotalCalories)
            : score.IsFinished
            ? WorkoutFormat.Time(score.Time)
            : workout.Plan.IsAmrap
                ? Localized.Format(AppResources.HeadlineAmrap, score.CompletedRounds, score.CompletedSegmentsInRound)
                : Localized.Format(AppResources.HeadlineSegments, score.CompletedSegments);
        Detail = string.Join(
            " · ",
            [
                Localized.Format(workout.Plan.IsIntervals ? AppResources.DetailWork : AppResources.DetailTotal, WorkoutFormat.Time(workout.TotalTime)),
                Localized.Format(workout.Plan.IsIntervals ? AppResources.DetailRests : AppResources.DetailTransitions, WorkoutFormat.Time(workout.TransitionTime)),
                .. workout.Plan.IsIntervals ? [Localized.Format(AppResources.DetailIntervalsTotal, WorkoutFormat.Time(workout.ElapsedTime))] : Array.Empty<string>(),
                $"{workout.TotalDistance.Meters} m",
                $"{workout.TotalCalories} cal",
            ]);
        if (!score.IsFinished && score.PartialWork.Amount > 0)
        {
            Detail = Localized.Format(AppResources.DetailCutSegment, WorkoutFormat.Work(score.PartialWork), Detail);
        }

        Machines.Clear();
        foreach (MachineSummary machine in workout.SummarizeByMachine())
        {
            Machines.Add($"{machine.Machine} · {machine.Distance.Meters} m · {WorkoutFormat.Pace(machine.AveragePace)} · {machine.AverageWatts:0} W · {machine.AverageStrokeRate:0} spm");
        }

        Segments.Clear();
        foreach (SegmentResult result in workout.Results)
        {
            Segments.Add(SegmentResultRow.For(result));
        }

        if (Segments.Count == 1)
        {
            // A single piece has nothing to compare with: its details open at once.
            Segments[0].IsExpanded = true;
        }

        HasResult = true;
    }

    public void Clear()
    {
        Workout = null;
        HasResult = false;
        Kicker = string.Empty;
        Headline = string.Empty;
        Detail = string.Empty;
        Chart = null;
        ChartLegend = string.Empty;
        Machines.Clear();
        Segments.Clear();
    }

    private void ShowZones(CompletedWorkout workout, int? maximumHeartRate)
    {
        Zones.Clear();
        IReadOnlyList<TimeSpan> times = maximumHeartRate is int maximum ? HeartRateZoneTimes.Of(workout, maximum) : [];
        TimeSpan longest = times.Count > 0 ? times.Max() : TimeSpan.Zero;
        if (longest <= TimeSpan.Zero)
        {
            ZonesHint = string.Empty;
            return;
        }

        string[] ranges = ["< 60 %", "60–70 %", "70–80 %", "80–90 %", "> 90 %"];
        for (int zone = 0; zone < times.Count; zone++)
        {
            Zones.Add(new HeartRateZoneRow(zone + 1, ranges[zone], times[zone], times[zone].TotalSeconds / longest.TotalSeconds));
        }

        ZonesHint = Localized.Format(AppResources.HeartRateZonesHint, maximumHeartRate!.Value);
    }

    private static string LegendOf(WorkoutChart chart)
    {
        string legend = chart.HasLines ? AppResources.ChartLegendLines : AppResources.ChartLegendBars;
        return chart.MaximumHeartRate > 0 ? legend + AppResources.ChartLegendHeart : legend;
    }
}

/// <summary>One heart rate zone in the result: its name and range, the time spent in it, and a bar as long as that time
/// against the zone where the most time went.</summary>
public sealed class HeartRateZoneRow(int zone, string range, TimeSpan time, double share)
{
    public string Name { get; } = $"Z{zone}";

    public string Range { get; } = range;

    public string Time { get; } = time.ToString(time >= TimeSpan.FromHours(1) ? @"h\:mm\:ss" : @"m\:ss", System.Globalization.CultureInfo.InvariantCulture);

    public double Share { get; } = share;

    public int Zone { get; } = zone;
}
