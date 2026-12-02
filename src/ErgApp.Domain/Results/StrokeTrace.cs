namespace ErgApp.Domain.Results;

/// <summary>A moment of a segment on a machine: time since the segment started and what the monitor said then.</summary>
public sealed record TracePoint(TimeSpan At, int Meters, int Watts, int StrokeRate, int? HeartRate);

/// <summary>
/// What happened inside a segment on a machine, about once a second: for the chart of power and heart rate in time,
/// and for the server to add the meters up again and see that they match the segment's totals.
/// </summary>
public sealed class StrokeTrace : IEquatable<StrokeTrace>
{
    /// <summary>Two hours at one point a second.</summary>
    public const int MostPoints = 7_200;

    public StrokeTrace(IEnumerable<TracePoint> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        Points = [.. points.Take(MostPoints)];
    }

    public IReadOnlyList<TracePoint> Points { get; }

    public bool Equals(StrokeTrace? other) => other is not null && Points.SequenceEqual(other.Points);

    public override bool Equals(object? obj) => Equals(obj as StrokeTrace);

    public override int GetHashCode() => Points.Count;
}
