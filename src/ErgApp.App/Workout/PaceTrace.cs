namespace ErgApp.App.Workout;

/// <summary>
/// The pace of the segment second by second, for the live pace chart: one point a second at most, standing still left
/// out, and halved when it grows too long, so an hour on the machine draws as smoothly as a sprint.
/// </summary>
public sealed class PaceTrace
{
    public const int MaximumPoints = 600;

    private static readonly TimeSpan s_slowest = TimeSpan.FromMinutes(10);
    private readonly List<PacePoint> _points = [];
    private double _stepSeconds = 1;

    public IReadOnlyList<PacePoint> Points => _points;

    public void Reset()
    {
        _points.Clear();
        _stepSeconds = 1;
    }

    /// <summary>Takes the pace at a moment of the segment; true when it became a new point of the chart.</summary>
    public bool Add(TimeSpan elapsed, TimeSpan pace)
    {
        if (pace <= TimeSpan.Zero || pace > s_slowest)
        {
            return false;
        }

        double seconds = elapsed.TotalSeconds;
        if (_points.Count > 0 && seconds < _points[^1].Seconds)
        {
            // The monitor started the segment again.
            Reset();
        }

        if (_points.Count > 0 && seconds - _points[^1].Seconds < _stepSeconds)
        {
            return false;
        }

        _points.Add(new PacePoint(seconds, pace.TotalSeconds));
        if (_points.Count >= MaximumPoints)
        {
            // Every other point goes, the first one stays: the line keeps its start and its shape.
            PacePoint[] kept = [.. _points.Where((_, index) => index % 2 == 0)];
            _points.Clear();
            _points.AddRange(kept);

            _stepSeconds *= 2;
        }

        return true;
    }
}

/// <summary>A moment of the segment and its pace, both in seconds.</summary>
public readonly record struct PacePoint(double Seconds, double PaceSeconds);
