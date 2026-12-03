using ErgApp.Application.Ergs;
using ErgApp.Concept2.Bluetooth;
using ErgApp.Domain.Results;

namespace ErgApp.Infrastructure.Bluetooth;

/// <summary>
/// Gathers, from the live figures of a segment, what its totals do not say: strokes, top power, top heart rate, drag
/// factor, how the strokes went (drive length, force, rhythm, the shape of the pull) and, in a piece programmed with
/// splits, each split as the PM5 closes it (its split data and additional split data, matched by split number). What the
/// PM5 reports at the end (its summary or split averages) wins over what was seen live.
/// </summary>
internal sealed class Pm5SegmentDetailsRecorder
{
    private int? _strokeCount;
    private int? _maximumWatts;
    private int? _maximumHeartRate;
    private int? _dragFactor;
    private readonly StrokeTechniqueTally _technique = new();
    private readonly SortedDictionary<int, (Pm5SplitIntervalData? Split, Pm5AdditionalSplitIntervalData? Additional)> _splits = [];

    public void Observe(ErgSample sample)
    {
        _strokeCount = sample.StrokeCount ?? _strokeCount;
        _dragFactor = sample.DragFactor ?? _dragFactor;
        _maximumWatts = Max(_maximumWatts, sample.Watts > 0 ? sample.Watts : null);
        _maximumHeartRate = Max(_maximumHeartRate, sample.HeartRate);
        _technique.Observe(sample.Stroke, sample.ForceCurve);
    }

    public void OnSplit(Pm5SplitIntervalData split)
    {
        ArgumentNullException.ThrowIfNull(split);
        _splits[split.IntervalNumber] = (split, _splits.GetValueOrDefault(split.IntervalNumber).Additional);
    }

    public void OnAdditionalSplit(Pm5AdditionalSplitIntervalData additional)
    {
        ArgumentNullException.ThrowIfNull(additional);
        _splits[additional.IntervalNumber] = (_splits.GetValueOrDefault(additional.IntervalNumber).Split, additional);
    }

    public void Reset()
    {
        _splits.Clear();
        _strokeCount = null;
        _maximumWatts = null;
        _maximumHeartRate = null;
        _dragFactor = null;
        _technique.Reset();
    }

    /// <summary>Puts the details on the measurement and starts again for the next segment.</summary>
    public SegmentMeasurement Complete(SegmentMeasurement measurement, Pm5EndOfWorkoutSummary? summary = null)
    {
        ArgumentNullException.ThrowIfNull(measurement);
        SegmentDetails details = new(
            _strokeCount,
            _maximumWatts,
            summary?.MaximumHeartRate ?? _maximumHeartRate,
            summary is { AverageDragFactor: > 0 } ? summary.AverageDragFactor : measurement.Details.DragFactor ?? _dragFactor,
            measurement.Details.Technique ?? _technique.Result());
        IReadOnlyList<SplitMeasurement> splits = Splits();
        Reset();
        return measurement with { Details = details, Splits = splits };
    }

    /// <summary>The splits that came with their time; a split whose additional data never arrived keeps only time and meters.</summary>
    private List<SplitMeasurement> Splits()
    {
        List<SplitMeasurement> splits = [];
        foreach ((Pm5SplitIntervalData? split, Pm5AdditionalSplitIntervalData? additional) in _splits.Values)
        {
            if (split is null || split.IntervalTime <= TimeSpan.Zero)
            {
                continue;
            }

            splits.Add(new SplitMeasurement(
                splits.Count + 1,
                Domain.Measures.Distance.FromMeters(split.IntervalDistanceMeters),
                split.IntervalTime,
                additional?.AverageStrokeRate,
                additional?.PowerWatts,
                additional?.TotalCalories,
                additional?.WorkHeartRate));
        }

        return splits;
    }

    private static int? Max(int? current, int? value) => value is int seen && (current is null || seen > current) ? seen : current;
}
