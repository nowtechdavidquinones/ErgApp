using ErgApp.Domain.Results;

namespace ErgApp.Application.Ergs;

/// <summary>
/// Adds up the strokes of a segment as the samples bring them: each stroke and each force curve once (a sample keeps
/// showing the last one until the next comes), then their averages and the average shape of the pull.
/// </summary>
public sealed class StrokeTechniqueTally
{
    private readonly double[] _curve = new double[StrokeTechnique.CurvePoints];
    private StrokeMetrics? _lastStroke;
    private ForceCurve? _lastCurve;
    private int _strokes;
    private int _curves;
    private double _length;
    private double _force;
    private double _peak;
    private double _maximum;
    private double _work;
    private TimeSpan _drive;
    private TimeSpan _recovery;

    public void Observe(StrokeMetrics? stroke, ForceCurve? curve)
    {
        if (stroke is not null && !ReferenceEquals(stroke, _lastStroke))
        {
            _lastStroke = stroke;
            if (stroke.DriveLengthMeters > 0 && stroke.AverageForceNewtons > 0)
            {
                _strokes++;
                _length += stroke.DriveLengthMeters;
                _force += stroke.AverageForceNewtons;
                _peak += stroke.PeakForceNewtons;
                _maximum = Math.Max(_maximum, stroke.PeakForceNewtons);
                _work += stroke.WorkJoules;
                _drive += stroke.DriveTime;
                _recovery += stroke.RecoveryTime;
            }
        }

        if (curve is not null && !ReferenceEquals(curve, _lastCurve))
        {
            _lastCurve = curve;
            double[] shape = curve.Resampled(StrokeTechnique.CurvePoints);
            for (int index = 0; index < shape.Length; index++)
            {
                _curve[index] += shape[index];
            }

            _curves++;
        }
    }

    /// <summary>
    /// Starts the next segment. The last stroke and curve are remembered, so the one the monitor sent before the segment
    /// began is not counted again in it.
    /// </summary>
    public void Reset()
    {
        Array.Clear(_curve);
        _strokes = 0;
        _curves = 0;
        _length = _force = _peak = _maximum = _work = 0;
        _drive = _recovery = TimeSpan.Zero;
    }

    /// <summary>The averages so far; none before the first measured stroke.</summary>
    public StrokeTechnique? Result()
    {
        if (_strokes == 0)
        {
            return null;
        }

        double[]? curve = null;
        if (_curves > 0)
        {
            double top = _curve.Max();
            curve = top > 0 ? [.. _curve.Select(point => Math.Clamp(point / top, 0, 1))] : null;
        }

        return new StrokeTechnique(_strokes, _length / _strokes, _force / _strokes, _peak / _strokes, _maximum, _drive / _strokes, _recovery / _strokes, _work / _strokes, curve);
    }
}
