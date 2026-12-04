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

/// <summary>An axis in round figures: from <paramref name="Low"/> to <paramref name="High"/>, a line every <paramref name="Step"/>.</summary>
public sealed record ChartScale(int Low, int High, int Step)
{
    private static readonly int[] s_steps = [5, 10, 20, 25, 50, 100, 200, 250, 500, 1000];

    /// <summary>Lines on the axis, at most this many gaps between them.</summary>
    private const int MostGaps = 4;

    /// <summary>The round figures where the lines go, low to high.</summary>
    public IEnumerable<int> Ticks => Enumerable.Range(0, ((High - Low) / Step) + 1).Select(index => Low + (index * Step));

    /// <summary>How far up the axis a value sits: 0 at the bottom, 1 at the top, never outside.</summary>
    public double Fraction(double value) => Math.Clamp((value - Low) / (High - Low), 0, 1);

    /// <summary>The round scale that holds everything from <paramref name="lowest"/> to <paramref name="highest"/>.</summary>
    public static ChartScale Around(int lowest, int highest)
    {
        lowest = Math.Max(lowest, 0);
        highest = Math.Max(highest, lowest + 1);
        int step = s_steps.FirstOrDefault(step => (Up(highest, step) - Down(lowest, step)) / step <= MostGaps, s_steps[^1]);
        return new ChartScale(Down(lowest, step), Up(highest, step), step);
    }

    private static int Down(int value, int step) => value / step * step;

    private static int Up(int value, int step) => Math.Max((value + step - 1) / step * step, Down(value, step) + step);
}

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

    /// <summary>
    /// There is something worth drawing: the trace second by second, or at least two segments or splits with power or
    /// heart rate to compare. A single figure is already in the summary; as a chart it would be one flat block.
    /// </summary>
    public bool HasData => HasLines
        ? Samples.Any(sample => sample.Watts > 0 || sample.HeartRate > 0)
        : Bars.Count(bar => bar.Watts > 0 || bar.HeartRate > 0) >= 2;

    /// <summary>The power over the whole time on the machines, each segment weighed by how long it lasted.</summary>
    public int AverageWatts
    {
        get
        {
            WorkoutChartBar[] powered = [.. Bars.Where(bar => bar.Watts > 0 && bar.Length > TimeSpan.Zero)];
            double seconds = powered.Sum(bar => bar.Length.TotalSeconds);
            return seconds > 0 ? (int)Math.Round(powered.Sum(bar => bar.Watts!.Value * bar.Length.TotalSeconds) / seconds) : 0;
        }
    }

    /// <summary>
    /// The watts the chart spans, in round figures: from just under the easy part of the effort to just over the
    /// hardest, so a steady piece shows how it moved instead of filling the chart. The first strokes and the odd slow
    /// one (the lowest tenth of the trace) stay under the axis.
    /// </summary>
    public ChartScale WattsScale
    {
        get
        {
            List<int> watts = [.. Bars.Where(bar => bar.Watts > 0).Select(bar => bar.Watts!.Value)];
            if (HasLines)
            {
                int[] traced = [.. Samples.Where(sample => sample.Watts > 0).Select(sample => sample.Watts).Order()];
                if (traced.Length > 0)
                {
                    watts.Add(traced[traced.Length / 10]);
                }
            }

            int lowest = watts.Count > 0 ? watts.Min() : 0;
            int highest = Math.Max(MaximumWatts, lowest);
            return ChartScale.Around((int)(lowest * 0.9), (int)Math.Ceiling(highest * 1.02));
        }
    }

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

    /// <summary>
    /// One segment on its own, from the moments the phone kept of it: its watts and pulse second by second, with its average.
    /// Empty without enough of them, since its figures already say the rest.
    /// </summary>
    public static WorkoutChart OfSegment(SegmentResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Machine is null || result.Trace is not { Points.Count: >= FewestSamplesForLines } trace)
        {
            return Empty;
        }

        SegmentMeasurement measurement = result.Measurement;
        WorkoutChartBar bar = new(
            TimeSpan.Zero,
            measurement.ElapsedTime,
            measurement.AverageWatts > 0 ? measurement.AverageWatts : null,
            measurement.AverageHeartRate,
            IsOnMachine: true);
        List<WorkoutChartSample> samples = [.. trace.Points.Select(point => new WorkoutChartSample(point.At, point.Watts, point.HeartRate))];
        TimeSpan duration = samples.Max(sample => sample.At) is TimeSpan last && last > measurement.ElapsedTime ? last : measurement.ElapsedTime;
        return new WorkoutChart([bar], duration > TimeSpan.Zero ? duration : TimeSpan.FromSeconds(1), samples);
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
