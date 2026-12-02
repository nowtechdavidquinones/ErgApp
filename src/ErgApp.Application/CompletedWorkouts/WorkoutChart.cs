using ErgApp.Domain.Results;

namespace ErgApp.Application.CompletedWorkouts;

/// <summary>One bar of a workout's chart: a segment (or a split of a single long piece) where it happened in time.</summary>
/// <param name="Start">From the start of the workout.</param>
/// <param name="Length">How long it lasted; the gaps between bars are the rests and changes of machine.</param>
/// <param name="Watts">The average power; null off the machines.</param>
/// <param name="HeartRate">The average heart rate, when a strap sent it.</param>
public sealed record WorkoutChartBar(TimeSpan Start, TimeSpan Length, int? Watts, int? HeartRate, bool IsOnMachine);

/// <summary>
/// The shape of a finished workout for its chart: power and heart rate segment by segment, laid out in time so the
/// rests show as gaps. A single long piece with splits is drawn split by split.
/// </summary>
public sealed record WorkoutChart(IReadOnlyList<WorkoutChartBar> Bars, TimeSpan Duration)
{
    public static WorkoutChart Empty { get; } = new([], TimeSpan.Zero);

    /// <summary>There is something to draw: a power or heart rate figure somewhere.</summary>
    public bool HasData => Bars.Any(bar => bar.Watts > 0 || bar.HeartRate > 0);

    public int MaximumWatts => Bars.Max(bar => bar.Watts) ?? 0;

    public int MaximumHeartRate => Bars.Max(bar => bar.HeartRate) ?? 0;

    public int MinimumHeartRate => Bars.Where(bar => bar.HeartRate > 0).Min(bar => bar.HeartRate) ?? 0;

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

        TimeSpan duration = bars.Max(bar => bar.Start + bar.Length);
        return new WorkoutChart(bars, duration > TimeSpan.Zero ? duration : TimeSpan.FromSeconds(1));
    }
}
