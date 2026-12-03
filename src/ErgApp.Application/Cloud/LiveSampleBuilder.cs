using ErgApp.Application.Ergs;
using ErgApp.Application.Workouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Cloud;

/// <summary>
/// The athlete's numbers of this second for the box's screen, from what the workout already shows: the segments done,
/// the monitor's last sample and the clock. The part of the plan done is worked out here, where the plan is known.
/// Only shown, never stored: the signed result at the end is what counts.
/// </summary>
public sealed class LiveSampleBuilder
{
    private readonly WorkoutPlan _plan;
    private readonly Func<WorkoutSegment, string> _stationName;
    private readonly int? _heartRateMaximum;
    private int _completed;
    private int? _total;
    private int _metersDone;
    private int _caloriesDone;
    private PlannedSegment? _current;
    private ErgSample? _sample;
    private bool _finished;
    private DateTimeOffset? _startedAt;
    private DateTimeOffset? _segmentStartedAt;

    /// <param name="stationName">What a station off the machines is called on the screen («Burpees · 10 reps»).</param>
    /// <param name="heartRateMaximum">The athlete's maximum heart rate, for the zone the screen colours; none when unknown.</param>
    public LiveSampleBuilder(WorkoutPlan plan, Func<WorkoutSegment, string> stationName, int? heartRateMaximum = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(stationName);
        _plan = plan;
        _stationName = stationName;
        _heartRateMaximum = heartRateMaximum is > 0 ? heartRateMaximum : null;
        _current = plan.OneRound.Count > 0 ? plan.OneRound[0] : null;
        _total = plan.IsAmrap ? null : plan.Sequence().Count();
    }

    public bool HasStarted => _startedAt is not null;

    public void Started(DateTimeOffset at)
    {
        _startedAt ??= at;
        _segmentStartedAt ??= at;
    }

    /// <param name="at">When it happened, for a station done against the clock (a plank of a minute).</param>
    public void Show(WorkoutProgress progress, DateTimeOffset? at = null)
    {
        ArgumentNullException.ThrowIfNull(progress);
        if (progress.CompletedSegments > _completed && progress.LastResult is { } done)
        {
            _metersDone += done.Measurement.Distance.Meters;
            _caloriesDone += done.Measurement.Calories;
            _sample = null;
            _segmentStartedAt = at ?? _segmentStartedAt;
        }

        _completed = progress.CompletedSegments;
        _total = progress.TotalSegments ?? _total;
        _current = progress.Next;
        _finished = progress.IsFinished;
    }

    public void Show(ErgLiveSample live)
    {
        ArgumentNullException.ThrowIfNull(live);
        if (_current?.Segment.Machine == live.Machine)
        {
            _sample = live.Sample;
        }
    }

    public CloudLiveSample Build(DateTimeOffset now, bool overRateCap = false)
    {
        WorkoutSegment? segment = _current?.Segment;
        MachineType? machine = segment?.Machine;
        ErgSample? sample = machine is null ? null : _sample;
        int roundLength = Math.Max(1, _plan.OneRound.Count);
        int count = Math.Clamp(_total ?? roundLength, 1, 100);
        int index = Math.Clamp(_total is null ? _completed % roundLength : _completed, 0, count - 1);
        int meters = _metersDone + (sample?.Distance.Meters ?? 0);
        int calories = _caloriesDone + (sample?.Calories ?? 0);
        int elapsedMs = _startedAt is DateTimeOffset started ? (int)Math.Clamp((now - started).TotalMilliseconds, 0, 86_400_000) : 0;
        return new CloudLiveSample(
            _startedAt is not null,
            _finished,
            machine is null ? null : NameOf(machine.Value),
            index,
            count,
            machine is null && segment is not null && !_finished ? Shorten(_stationName(segment)) : null,
            elapsedMs,
            Math.Clamp(meters, 0, 1_000_000),
            Math.Clamp(calories, 0, 99_999),
            PaceOf(sample, machine),
            sample is null ? null : Math.Min(sample.Watts, 3_000),
            sample is null ? null : Math.Min(sample.StrokeRate, 250),
            sample?.HeartRate is int heart && heart <= 250 ? heart : null,
            sample?.HeartRate is int beats && _heartRateMaximum is int maximum ? Math.Clamp(HeartRateZones.ZoneOf(beats, maximum), 1, 5) : null,
            Progress(now, segment, sample),
            overRateCap,
            _finished ? 1 : _startedAt is null ? 0 : ShareOf(now, segment, sample));
    }

    /// <summary>The part of the plan done: segments done and the share of the current one, or the AMRAP's time gone.</summary>
    private double Progress(DateTimeOffset now, WorkoutSegment? segment, ErgSample? sample)
    {
        if (_finished)
        {
            return 1;
        }

        if (_plan.Scoring is AmrapScoring amrap)
        {
            return _startedAt is DateTimeOffset started ? Math.Clamp((now - started) / amrap.Duration, 0, 1) : 0;
        }

        int total = Math.Max(1, _total ?? 1);
        return Math.Clamp((_completed + ShareOf(now, segment, sample)) / total, 0, 1);
    }

    /// <summary>
    /// The share of the current segment done: from the monitor on a machine, from the clock at a station against the
    /// clock; nothing at a station of repetitions or distance, which nothing measures until the athlete marks it done.
    /// </summary>
    private double ShareOf(DateTimeOffset now, WorkoutSegment? segment, ErgSample? sample)
    {
        double share = (segment?.Target, sample) switch
        {
            (DistanceTarget distance, { } done) => (double)done.Distance.Meters / distance.Distance.Meters,
            (TimeTarget time, { } done) => done.ElapsedTime / time.Duration,
            (CaloriesTarget target, { Calories: int burnt }) => (double)burnt / target.Calories,
            (TimeTarget time, null) when segment.IsManual && _segmentStartedAt is DateTimeOffset since => (now - since) / time.Duration,
            _ => 0,
        };
        return Math.Clamp(share, 0, 1);
    }

    private static int? PaceOf(ErgSample? sample, MachineType? machine)
    {
        if (sample?.CurrentSpeedMetersPerSecond is not double speed)
        {
            return null;
        }

        double reference = machine == MachineType.BikeErg ? 1000 : 500;
        int pace = (int)Math.Round(reference / speed * 1000);
        return pace is >= 30_000 and <= 1_800_000 ? pace : null;
    }

    private static string NameOf(MachineType machine) => machine switch
    {
        MachineType.SkiErg => "ski",
        MachineType.BikeErg => "bike",
        _ => "row",
    };

    private static string Shorten(string name) => name.Length <= 40 ? name : name[..39] + "…";
}
