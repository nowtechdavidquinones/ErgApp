using ErgApp.Application.Ergs;
using ErgApp.Concept2.Bluetooth;
using ErgApp.Domain.Results;

namespace ErgApp.Infrastructure.Bluetooth;

/// <summary>
/// Gathers, from the live figures of a segment, what its totals do not say: strokes, top power, top heart rate and drag factor.
/// What the PM5 reports at the end (its summary or split averages) wins over what was seen live.
/// </summary>
internal sealed class Pm5SegmentDetailsRecorder
{
    private int? _strokeCount;
    private int? _maximumWatts;
    private int? _maximumHeartRate;
    private int? _dragFactor;

    public void Observe(ErgSample sample)
    {
        _strokeCount = sample.StrokeCount ?? _strokeCount;
        _dragFactor = sample.DragFactor ?? _dragFactor;
        _maximumWatts = Max(_maximumWatts, sample.Watts > 0 ? sample.Watts : null);
        _maximumHeartRate = Max(_maximumHeartRate, sample.HeartRate);
    }

    public void Reset()
    {
        _strokeCount = null;
        _maximumWatts = null;
        _maximumHeartRate = null;
        _dragFactor = null;
    }

    /// <summary>Puts the details on the measurement and starts again for the next segment.</summary>
    public SegmentMeasurement Complete(SegmentMeasurement measurement, Pm5EndOfWorkoutSummary? summary = null)
    {
        ArgumentNullException.ThrowIfNull(measurement);
        SegmentDetails details = new(
            _strokeCount,
            _maximumWatts,
            summary?.MaximumHeartRate ?? _maximumHeartRate,
            summary is { AverageDragFactor: > 0 } ? summary.AverageDragFactor : measurement.Details.DragFactor ?? _dragFactor);
        Reset();
        return measurement with { Details = details };
    }

    private static int? Max(int? current, int? value) => value is int seen && (current is null || seen > current) ? seen : current;
}
