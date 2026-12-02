using ErgApp.Domain.Results;

namespace ErgApp.Application.CompletedWorkouts;

/// <summary>One bar of a workout's chart: a segment (or a split of a single long piece) where it happened in time.</summary>
/// <param name="Start">From the start of the workout.</param>
/// <param name="Length">How long it lasted; the gaps between bars are the rests and changes of machine.</param>
/// <param name="Watts">The average power; null off the machines.</param>
/// <param name="HeartRate">The average heart rate, when a strap sent it.</param>
public sealed record WorkoutChartBar(TimeSpan Start, TimeSpan Length, int? Watts, int? HeartRate, bool IsOnMachine);

/// <summary>A moment recorded on a machine, from the start of the workout: what the monitor said then.</summary>
public sealed record WorkoutChartSample(TimeSpan At, int Watts, int? HeartRate);

/// <summary>
/// The shape of a finished workout for its chart: power and heart rate segment by segment, laid out in time so the
/// rests show as gaps. A single long piece with splits is drawn split by split.
/// </summary>
/// <param name="Samples">The moments recorded second by second, when the phone kept them: the chart draws them as lines.</param>
public sealed record WorkoutChart(IReadOnlyList<WorkoutChartBar> Bars, TimeSpan Duration, IReadOnlyList<WorkoutChartSample> Samples)
{
    /// <summary>Fewer than this and the lines say nothing: the bars alone are drawn.</summary>
    public const int FewestSamplesForLines = 10;

    public static WorkoutChart Empty { get; } = new([], TimeSpan.Zero, []);

    public bool HasLines => Samples.Count >= FewestSamplesForLines;

    /// <summary>There is something to draw: a power or heart rate figure somewhere.</summary>
    public bool HasData => Bars.Any(bar => bar.Watts > 0 || bar.HeartRate > 0) || (HasLines && Samples.Any(sample => sample.Watts > 0 || sample.HeartRate > 0));

    public int MaximumWatts => Math.Max(Bars.Max(bar => bar.Watts) ?? 0, HasLines ? Samples.Max(sample => sample.Watts) : 0);

    public int MaximumHeartRate => Math.Max(Bars.Max(bar => bar.HeartRate) ?? 0, HasLines ? Samples.Max(sample => sample.HeartRate) ?? 0 : 0);

    public int MinimumHeartRate
    {
        get
        {
            IEnumerable<int?> beats = Bars.Select(bar => bar.HeartRate).Concat(HasLines ? Samples.Select(sample => sample.HeartRate) : []);
            return beats.Where(beat => beat > 0).Min() ?? 0;
        }
    }

    public static WorkoutChart Of(CompletedWorkout workout)
    {
        ArgumentNullException.ThrowIfNull(workout);
        if (workout.Results.Count == 0)
        {
            return Empty;
        }

        DateTimeOffset start = workout.Results[0].StartedAt;
        List<WorkoutChartBar> bars = [];
        if (workout.Results is [{ Measurement.Splits.Count: > 1 } only])
        {
            TimeSpan at = TimeSpan.Zero;
            foreach (SplitMeasurement split in only.Measurement.Splits)
            {
                bars.Add(new WorkoutChartBar(at, split.ElapsedTime, split.AverageWatts, split.HeartRate, true));
                at += split.ElapsedTime;
            }
        }
        else
        {
            foreach (SegmentResult result in workout.Results)
            {
                bool onMachine = result.Machine is not null;
                bars.Add(new WorkoutChartBar(
                    result.StartedAt - start,
                    result.Measurement.ElapsedTime,
                    onMachine && result.Measurement.AverageWatts > 0 ? result.Measurement.AverageWatts : null,
                    result.Measurement.AverageHeartRate,
                    onMachine));
            }
        }

        List<WorkoutChartSample> samples = [.. workout.Results
            .Where(result => result.Trace is not null)
            .SelectMany(result => result.Trace!.Points.Select(point => new WorkoutChartSample(result.StartedAt - start + point.At, point.Watts, point.HeartRate)))];
        TimeSpan duration = bars.Max(bar => bar.Start + bar.Length);
        return new WorkoutChart(bars, duration > TimeSpan.Zero ? duration : TimeSpan.FromSeconds(1), samples);
    }
}
