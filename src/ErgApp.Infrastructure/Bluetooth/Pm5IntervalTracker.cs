using ErgApp.Application.Ergs;
using ErgApp.Concept2.Bluetooth;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Infrastructure.Bluetooth;

/// <summary>
/// Follows a variable interval workout on a PM5: each interval is closed when the PM5 sends its split/interval data
/// (0x0037 with 0x0038, which carry the same interval number), and the live totals are shown for the current interval only.
/// When the end of the workout comes first, or an interval was missed during a lost link, the missing intervals are worked out
/// from the totals the PM5 still has.
/// </summary>
internal sealed class Pm5IntervalTracker
{
    private readonly Pm5IntervalCounter _time = new(tolerance: 1);
    private readonly Pm5IntervalCounter _meters = new(tolerance: 5);
    private readonly Pm5IntervalCounter _calories = new(tolerance: 2);
    private readonly Pm5IntervalCounter _strokes = new(tolerance: 2);
    private int _lastStrokeTotal;
    private IReadOnlyList<ErgInterval> _intervals = [];
    private int _closed;
    private TimeSpan _closedTime;
    private double _closedMeters;
    private int _closedCalories;
    private int? _lastClosedNumber;
    private Pm5SplitIntervalData? _split;
    private Pm5AdditionalSplitIntervalData? _additionalSplit;
    private bool _isResting;

    public bool IsFollowing => _intervals.Count > 0;

    public int Remaining => IsFollowing ? _intervals.Count - _closed : 0;

    public void Follow(IReadOnlyList<ErgInterval> intervals)
    {
        _intervals = intervals;
        _closed = 0;
        _closedTime = TimeSpan.Zero;
        _closedMeters = 0;
        _closedCalories = 0;
        _lastClosedNumber = null;
        _split = null;
        _additionalSplit = null;
        _isResting = false;
        _time.Restart();
        _meters.Restart();
        _calories.Restart();
        _strokes.Restart();
        _lastStrokeTotal = 0;
    }

    public void Stop()
    {
        _intervals = [];
    }

    public IReadOnlyList<SegmentMeasurement> OnSplit(Pm5SplitIntervalData split, Pm5Latest latest)
    {
        if (!IsFollowing || split.IntervalNumber == _lastClosedNumber)
        {
            return [];
        }

        List<SegmentMeasurement> closed = CloseSkippedBefore(split.IntervalNumber, latest);
        if (_additionalSplit is not null && _additionalSplit.IntervalNumber != split.IntervalNumber)
        {
            _additionalSplit = null;
        }

        _split = split;
        CloseWhenComplete(closed, latest);
        return closed;
    }

    public IReadOnlyList<SegmentMeasurement> OnAdditionalSplit(Pm5AdditionalSplitIntervalData additionalSplit, Pm5Latest latest)
    {
        if (!IsFollowing || additionalSplit.IntervalNumber == _lastClosedNumber)
        {
            return [];
        }

        List<SegmentMeasurement> closed = CloseSkippedBefore(additionalSplit.IntervalNumber, latest);
        if (_split is not null && _split.IntervalNumber != additionalSplit.IntervalNumber)
        {
            _split = null;
        }

        _additionalSplit = additionalSplit;
        CloseWhenComplete(closed, latest);
        return closed;
    }

    /// <summary>The workout is over: whatever intervals are still open close now, the last one with the workout totals.</summary>
    public IReadOnlyList<SegmentMeasurement> OnWorkoutEnd(Pm5EndOfWorkoutSummary? summary, Pm5Latest latest)
    {
        List<SegmentMeasurement> closed = [];
        if (!IsFollowing)
        {
            return closed;
        }

        while (Remaining > 1)
        {
            closed.Add(Close(Estimated(_intervals[_closed], latest), number: null));
        }

        if (Remaining == 1)
        {
            closed.Add(Close(LastFromTotals(summary, latest), number: null));
        }

        return closed;
    }

    /// <summary>Watches the rests the PM5 counts between intervals: nothing is shown during them, and the next interval starts from what the totals hold when they end.</summary>
    public void OnGeneralStatus(Pm5GeneralStatus status, Pm5AdditionalStatus2? additionalStatus2)
    {
        if (!IsFollowing)
        {
            return;
        }

        bool isResting = status.WorkoutState == Pm5WorkoutState.IntervalRest;
        if (!_isResting && isResting)
        {
            _time.StartRest();
            _meters.StartRest();
            _calories.StartRest();
            _strokes.StartRest();
        }
        else if (_isResting && !isResting)
        {
            _time.ResumeAfterRest(status.ElapsedTime.TotalSeconds);
            _meters.ResumeAfterRest(status.DistanceMeters);
            if (additionalStatus2 is not null)
            {
                _calories.ResumeAfterRest(additionalStatus2.TotalCalories);
            }
        }

        _isResting = isResting;
    }

    /// <summary>The live figures of the current interval; none while the PM5 counts a rest.</summary>
    public ErgSample? InCurrentInterval(ErgSample sample)
    {
        if (!IsFollowing)
        {
            return sample;
        }

        if (_isResting)
        {
            return null;
        }

        return new ErgSample(
            TimeSpan.FromSeconds(_time.InCurrentInterval(sample.ElapsedTime.TotalSeconds)),
            Distance.FromMeters((int)Math.Floor(_meters.InCurrentInterval(sample.Distance.Meters))),
            sample.StrokeRate,
            sample.Watts,
            sample.HeartRate,
            sample.CurrentSpeedMetersPerSecond,
            sample.Calories is int calories ? (int)_calories.InCurrentInterval(calories) : null)
        {
            StrokeCount = sample.StrokeCount is int strokes ? StrokesInCurrentInterval(strokes) : null,
            DragFactor = sample.DragFactor,
            ProjectedTime = sample.ProjectedTime,
            ProjectedDistanceMeters = sample.ProjectedDistanceMeters,
            Stroke = sample.Stroke,
        };
    }

    /// <summary>The split data carries no stroke count, so an interval closes at the total last seen.</summary>
    private int StrokesInCurrentInterval(int total)
    {
        _lastStrokeTotal = total;
        return (int)_strokes.InCurrentInterval(total);
    }

    /// <summary>The current interval so far, for a workout cut short by a time cap.</summary>
    public SegmentMeasurement? CurrentIntervalSoFar(Pm5Latest latest)
    {
        if (!IsFollowing || _isResting || latest.GeneralStatus is not Pm5GeneralStatus status)
        {
            return null;
        }

        TimeSpan time = TimeSpan.FromSeconds(_time.InCurrentInterval(status.ElapsedTime.TotalSeconds));
        if (time <= TimeSpan.Zero)
        {
            return null;
        }

        return new SegmentMeasurement(
            Distance.FromMeters((int)Math.Floor(_meters.InCurrentInterval(status.DistanceMeters))),
            time,
            latest.AdditionalStatus2 is { } additional2 ? (int)_calories.InCurrentInterval(additional2.TotalCalories) : 0,
            latest.AdditionalStatus?.StrokeRate ?? 0,
            latest.AdditionalStatus2?.AveragePowerWatts ?? 0,
            latest.AdditionalStatus?.HeartRate);
    }

    private void CloseWhenComplete(List<SegmentMeasurement> closed, Pm5Latest latest)
    {
        if (_split is null || _additionalSplit is null || Remaining == 0)
        {
            return;
        }

        Pm5SplitIntervalData split = _split;
        Pm5AdditionalSplitIntervalData additional = _additionalSplit;
        _split = null;
        _additionalSplit = null;
        if (split.IntervalTime <= TimeSpan.Zero)
        {
            closed.Add(Close(Estimated(_intervals[_closed], latest), split.IntervalNumber));
            return;
        }

        closed.Add(Close(
            new SegmentMeasurement(
                Distance.FromMeters(split.IntervalDistanceMeters),
                split.IntervalTime,
                additional.TotalCalories,
                additional.AverageStrokeRate,
                additional.PowerWatts,
                additional.WorkHeartRate)
            {
                Details = new SegmentDetails(dragFactor: additional.AverageDragFactor),
            },
            split.IntervalNumber));
    }

    /// <summary>A jump in the interval number means intervals ended while the link was down; they are worked out, not lost.</summary>
    private List<SegmentMeasurement> CloseSkippedBefore(int intervalNumber, Pm5Latest latest)
    {
        List<SegmentMeasurement> closed = [];
        if (_lastClosedNumber is not int last)
        {
            return closed;
        }

        for (int skipped = last + 1; skipped < intervalNumber && Remaining > 1; skipped++)
        {
            closed.Add(Close(Estimated(_intervals[_closed], latest), skipped));
        }

        return closed;
    }

    private SegmentMeasurement Close(SegmentMeasurement measurement, int? number)
    {
        _closed++;
        _closedTime += measurement.ElapsedTime;
        _closedMeters += measurement.Distance.Meters;
        _closedCalories += measurement.Calories;
        _lastClosedNumber = number ?? (_lastClosedNumber + 1);
        _time.CloseInterval(_closedTime.TotalSeconds);
        _meters.CloseInterval(_closedMeters);
        _calories.CloseInterval(_closedCalories);
        _strokes.CloseInterval(_lastStrokeTotal);
        if (Remaining == 0)
        {
            Stop();
        }

        return measurement;
    }

    private SegmentMeasurement LastFromTotals(Pm5EndOfWorkoutSummary? summary, Pm5Latest latest)
    {
        if (summary is not null && summary.ElapsedTime > _closedTime)
        {
            int calories = latest.AdditionalStatus2 is { } additional2 && additional2.TotalCalories >= _closedCalories
                ? additional2.TotalCalories - _closedCalories
                : 0;
            return new SegmentMeasurement(
                Distance.FromMeters(Math.Max(0, (int)Math.Floor(summary.DistanceMeters - _closedMeters))),
                summary.ElapsedTime - _closedTime,
                calories,
                summary.AverageStrokeRate,
                latest.AdditionalStatus2?.AveragePowerWatts ?? 0,
                summary.AverageHeartRate);
        }

        if (latest.AdditionalStatus2 is { LastSplitTime.Ticks: > 0 } withLastSplit)
        {
            return new SegmentMeasurement(
                Distance.FromMeters(withLastSplit.LastSplitDistanceMeters),
                withLastSplit.LastSplitTime,
                0,
                latest.AdditionalStatus?.StrokeRate ?? 0,
                withLastSplit.SplitAveragePowerWatts,
                latest.AdditionalStatus?.HeartRate);
        }

        return Estimated(_intervals[_closed], latest);
    }

    /// <summary>An interval nothing was heard about: its target is what it did, and the rest comes from the average pace.</summary>
    private static SegmentMeasurement Estimated(ErgInterval interval, Pm5Latest latest)
    {
        TimeSpan pace = latest.AdditionalStatus?.AveragePace is { Ticks: > 0 } averagePace ? averagePace : TimeSpan.FromMinutes(2);
        double metersPerSecond = 500 / pace.TotalSeconds;
        (int meters, TimeSpan time, int calories) = interval.Target switch
        {
            DistanceTarget distance => (distance.Distance.Meters, TimeSpan.FromSeconds(distance.Distance.Meters / metersPerSecond), 0),
            TimeTarget duration => ((int)(duration.Duration.TotalSeconds * metersPerSecond), duration.Duration, 0),
            CaloriesTarget target => (0, latest.AdditionalStatus2?.LastSplitTime is { Ticks: > 0 } last ? last : TimeSpan.FromMinutes(1), target.Calories),
            _ => (0, TimeSpan.FromMinutes(1), 0),
        };

        return new SegmentMeasurement(
            Distance.FromMeters(meters),
            time,
            calories,
            latest.AdditionalStatus?.StrokeRate ?? 0,
            latest.AdditionalStatus2?.AveragePowerWatts ?? 0,
            latest.AdditionalStatus?.HeartRate);
    }
}

/// <summary>The last status messages a PM5 sent.</summary>
internal sealed record Pm5Latest(Pm5GeneralStatus? GeneralStatus, Pm5AdditionalStatus? AdditionalStatus, Pm5AdditionalStatus2? AdditionalStatus2);
