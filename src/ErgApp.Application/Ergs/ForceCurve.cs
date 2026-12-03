namespace ErgApp.Application.Ergs;

/// <summary>
/// The shape of one drive as the monitor drew it: the force along the pull, in its own units (only the shape counts;
/// the stroke data gives the force in newtons). A curve that does not start and end low, or is too short, is a
/// broken one (a lost message) and is not taken.
/// </summary>
public sealed record ForceCurve
{
    private const int FewestPoints = 8;
    private const double EdgeShare = 0.45;

    private ForceCurve(IReadOnlyList<double> points)
    {
        Points = points;
    }

    public IReadOnlyList<double> Points { get; }

    public static ForceCurve? TryFrom(IReadOnlyList<int> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (points.Count < FewestPoints)
        {
            return null;
        }

        int peak = points.Max();
        if (peak <= 0 || points[0] > peak * EdgeShare || points[^1] > peak * EdgeShare)
        {
            return null;
        }

        return new ForceCurve([.. points.Select(point => (double)Math.Max(0, point))]);
    }

    /// <summary>The shape over a fixed number of points, from 0 to 1 of its peak, so curves of any length can be averaged.</summary>
    public double[] Resampled(int count)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 2);
        double peak = Points.Max();
        double[] shape = new double[count];
        for (int index = 0; index < count; index++)
        {
            double at = (double)index / (count - 1) * (Points.Count - 1);
            int low = (int)Math.Floor(at);
            int high = Math.Min(low + 1, Points.Count - 1);
            double value = Points[low] + ((Points[high] - Points[low]) * (at - low));
            shape[index] = peak > 0 ? Math.Clamp(value / peak, 0, 1) : 0;
        }

        return shape;
    }
}
