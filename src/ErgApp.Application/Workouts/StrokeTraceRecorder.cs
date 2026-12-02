using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Results;

namespace ErgApp.Application.Workouts;

/// <summary>
/// Keeps what each monitor says during a workout, about once a second, with the moment it arrived; when the workout
/// ends, each segment on a machine gets the moments that fall inside it. It sits beside the live screen (it sees the
/// same samples) and never slows it down: a sample is only stored.
/// </summary>
public sealed class StrokeTraceRecorder(TimeProvider timeProvider) : IProgress<ErgLiveSample>
{
    private static readonly TimeSpan s_everySecond = TimeSpan.FromSeconds(1);

    /// <summary>A few hours of a workout on three machines, at one sample a second.</summary>
    private const int MostSamples = 3 * StrokeTrace.MostPoints;

    private readonly Lock _lock = new();
    private readonly List<(DateTimeOffset At, MachineType Machine, ErgSample Sample)> _samples = [];
    private readonly Dictionary<MachineType, DateTimeOffset> _lastKept = [];

    public void Report(ErgLiveSample value)
    {
        ArgumentNullException.ThrowIfNull(value);
        DateTimeOffset now = timeProvider.GetUtcNow();
        lock (_lock)
        {
            if (_samples.Count >= MostSamples || (_lastKept.TryGetValue(value.Machine, out DateTimeOffset last) && now - last < s_everySecond))
            {
                return;
            }

            _lastKept[value.Machine] = now;
            _samples.Add((now, value.Machine, value.Sample));
        }
    }

    /// <summary>The workout with, in each segment on a machine, what its monitor said while it lasted.</summary>
    public CompletedWorkout Attach(CompletedWorkout workout)
    {
        ArgumentNullException.ThrowIfNull(workout);
        lock (_lock)
        {
            return workout.Traced(TraceOf);
        }
    }

    private StrokeTrace? TraceOf(SegmentResult result)
    {
        if (result.Machine is not MachineType machine)
        {
            return null;
        }

        DateTimeOffset end = result.FinishedAt + s_everySecond;
        List<TracePoint> points = [.. _samples
            .Where(sample => sample.Machine == machine && sample.At >= result.StartedAt && sample.At <= end)
            .Select(sample => new TracePoint(sample.At - result.StartedAt, sample.Sample.Distance.Meters, sample.Sample.Watts, sample.Sample.StrokeRate, sample.Sample.HeartRate))];
        return points.Count == 0 ? null : new StrokeTrace(points);
    }
}
