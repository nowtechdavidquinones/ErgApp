using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.FreeWorkouts;

/// <summary>
/// Adds up a free workout: the monitor runs no program (Just Row), and every piece the athlete does counts, on one machine or
/// several. When the monitor starts counting from zero again, or the athlete moves to another machine, a new piece begins.
/// </summary>
public sealed class FreeWorkoutTally(TimeProvider timeProvider)
{
    private static readonly TimeSpan s_resetTolerance = TimeSpan.FromSeconds(2);
    private const int ResetToleranceMeters = 5;

    private readonly List<Piece> _closed = [];
    private Piece? _current;

    public TimeSpan TotalTime => _closed.Aggregate(TimeSpan.Zero, (total, piece) => total + piece.Elapsed) + (_current?.Elapsed ?? TimeSpan.Zero);

    public int TotalMeters => _closed.Sum(piece => piece.Meters) + (_current?.Meters ?? 0);

    public int TotalCalories => _closed.Sum(piece => piece.Calories) + (_current?.Calories ?? 0);

    public int Pieces => _closed.Count + (_current is null ? 0 : 1);

    public bool HasWork => TotalMeters > 0;

    public void Observe(MachineType machine, ErgSample sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        if (sample.ElapsedTime <= TimeSpan.Zero && sample.Distance.Meters <= 0)
        {
            return;
        }

        bool startsAgain = _current is not null
            && (_current.Machine != machine
                || sample.ElapsedTime + s_resetTolerance < _current.Elapsed
                || sample.Distance.Meters + ResetToleranceMeters < _current.Meters);
        if (startsAgain)
        {
            CloseCurrent();
        }

        _current ??= new Piece(machine, timeProvider.GetUtcNow() - sample.ElapsedTime);
        _current.Take(sample);
    }

    /// <summary>The athlete stopped on this machine; the monitor's own figures for the piece, if it gave them, are the ones kept.</summary>
    public void Close(MachineType machine, SegmentMeasurement? fromMonitor)
    {
        if (_current is null || _current.Machine != machine)
        {
            return;
        }

        if (fromMonitor is not null && fromMonitor.ElapsedTime + s_resetTolerance >= _current.Elapsed)
        {
            _current.TakeFinal(fromMonitor);
        }

        CloseCurrent();
    }

    /// <summary>The workout as it went, one segment per piece; nothing when no metre was done.</summary>
    public CompletedWorkout? ToCompletedWorkout(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        CloseCurrent();
        List<Piece> pieces = [.. _closed.Where(piece => piece.Meters > 0 && piece.Elapsed > TimeSpan.Zero)];
        if (pieces.Count == 0)
        {
            return null;
        }

        List<WorkoutSegment> segments = [.. pieces.Select(piece => new WorkoutSegment(piece.Machine, new DistanceTarget(Distance.FromMeters(piece.Meters))))];
        WorkoutPlan plan = new(WorkoutPlanId.New(), name, [new WorkoutBlock(segments, rounds: 1)], new ForTimeScoring(TransitionTiming.Excluded));
        List<SegmentResult> results = [];
        DateTimeOffset earliest = DateTimeOffset.MinValue;
        for (int index = 0; index < pieces.Count; index++)
        {
            Piece piece = pieces[index];
            DateTimeOffset startedAt = piece.StartedAt < earliest ? earliest : piece.StartedAt;
            SegmentMeasurement measurement = piece.Measure();
            results.Add(new SegmentResult(segments[index], startedAt, measurement));
            earliest = startedAt + measurement.ElapsedTime;
        }

        return new CompletedWorkout(CompletedWorkoutId.New(), plan, results);
    }

    private void CloseCurrent()
    {
        if (_current is not null)
        {
            _closed.Add(_current);
            _current = null;
        }
    }

    private sealed class Piece(MachineType machine, DateTimeOffset startedAt)
    {
        private long _strokeRateSum;
        private int _strokeRateCount;
        private long _wattsSum;
        private int _wattsCount;
        private long _heartRateSum;
        private int _heartRateCount;
        private int? _strokeCount;
        private int? _maximumWatts;
        private int? _maximumHeartRate;
        private int? _dragFactor;
        private int? _finalStrokeRate;
        private int? _finalWatts;
        private int? _finalHeartRate;
        private StrokeTechnique? _finalTechnique;
        private readonly StrokeTechniqueTally _technique = new();

        public MachineType Machine { get; } = machine;

        public DateTimeOffset StartedAt { get; } = startedAt;

        public TimeSpan Elapsed { get; private set; }

        public int Meters { get; private set; }

        public int Calories { get; private set; }

        public void Take(ErgSample sample)
        {
            Elapsed = sample.ElapsedTime > Elapsed ? sample.ElapsedTime : Elapsed;
            Meters = Math.Max(Meters, sample.Distance.Meters);
            Calories = sample.Calories is int calories ? Math.Max(Calories, calories) : Calories;
            _strokeCount = sample.StrokeCount ?? _strokeCount;
            _dragFactor = sample.DragFactor ?? _dragFactor;
            _technique.Observe(sample.Stroke, sample.ForceCurve);
            if (sample.StrokeRate > 0)
            {
                _strokeRateSum += sample.StrokeRate;
                _strokeRateCount++;
            }

            if (sample.Watts > 0)
            {
                _wattsSum += sample.Watts;
                _wattsCount++;
                _maximumWatts = Math.Max(_maximumWatts ?? 0, sample.Watts);
            }

            if (sample.HeartRate is int heartRate)
            {
                _heartRateSum += heartRate;
                _heartRateCount++;
                _maximumHeartRate = Math.Max(_maximumHeartRate ?? 0, heartRate);
            }
        }

        public void TakeFinal(SegmentMeasurement measurement)
        {
            Elapsed = measurement.ElapsedTime;
            Meters = Math.Max(Meters, measurement.Distance.Meters);
            Calories = Math.Max(Calories, measurement.Calories);
            _finalStrokeRate = measurement.AverageStrokeRate > 0 ? measurement.AverageStrokeRate : null;
            _finalWatts = measurement.AverageWatts > 0 ? measurement.AverageWatts : null;
            _finalHeartRate = measurement.AverageHeartRate;
            _strokeCount = measurement.Details.StrokeCount ?? _strokeCount;
            _dragFactor = measurement.Details.DragFactor ?? _dragFactor;
            _finalTechnique = measurement.Details.Technique;
        }

        public SegmentMeasurement Measure()
        {
            int strokeRate = _finalStrokeRate ?? Average(_strokeRateSum, _strokeRateCount) ?? 0;
            int watts = _finalWatts ?? Average(_wattsSum, _wattsCount) ?? 0;
            int? heartRate = _finalHeartRate ?? Average(_heartRateSum, _heartRateCount);
            return new SegmentMeasurement(Distance.FromMeters(Meters), Elapsed, Calories, strokeRate, watts, heartRate)
            {
                Details = new SegmentDetails(_strokeCount, _maximumWatts, _maximumHeartRate, _dragFactor, _finalTechnique ?? _technique.Result()),
            };
        }

        private static int? Average(long sum, int count) => count == 0 ? null : (int)Math.Round((double)sum / count);
    }
}
