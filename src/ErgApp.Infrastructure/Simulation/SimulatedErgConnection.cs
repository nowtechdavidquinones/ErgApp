using System.Threading.Channels;

using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Infrastructure.Simulation;

public sealed class SimulatedErgConnection : IErgConnection
{
    internal static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(250);
    internal static readonly TimeSpan StartDelay = TimeSpan.FromSeconds(2);

    private readonly TimeProvider _timeProvider;
    private readonly SimulatedAthlete _athlete;
    private readonly Lock _progressLock = new();
    private readonly Channel<ErgSample> _samples = Channel.CreateBounded<ErgSample>(
        new BoundedChannelOptions(32) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
    private readonly Channel<SegmentMeasurement> _measurements = Channel.CreateUnbounded<SegmentMeasurement>(
        new UnboundedChannelOptions { SingleReader = true });

    private CancellationTokenSource? _segment;
    private Task _running = Task.CompletedTask;
    private TimeSpan _elapsed;
    private double _meters;
    private double _calories;
    private int _isDisposed;
    private int _lastStroke = -1;
    private StrokeMetrics? _stroke;
    private ForceCurve? _curve;
    private readonly StrokeTechniqueTally _technique = new();

    internal SimulatedErgConnection(string serialNumber, MachineType machine, TimeProvider timeProvider)
    {
        SerialNumber = serialNumber;
        Machine = machine;
        _timeProvider = timeProvider;
        _athlete = SimulatedAthlete.On(machine);
    }

    public event EventHandler<ErgConnectionState>? StateChanged
    {
        add { }
        remove { }
    }

    public event EventHandler<ErgReadiness>? ReadinessChanged;

    public string SerialNumber { get; }

    public MachineType Machine { get; }

    public ErgReadiness Readiness { get; private set; }

    public ErgConnectionState State => Volatile.Read(ref _isDisposed) == 1 ? ErgConnectionState.Disconnected : ErgConnectionState.Connected;

    /// <summary>Like a PM5 with variable intervals.</summary>
    public int MaximumSegmentsPerProgram => 50;

    public async Task ProgramSegmentsAsync(IReadOnlyList<ErgInterval> segments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(segments);
        ArgumentOutOfRangeException.ThrowIfZero(segments.Count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(segments.Count, MaximumSegmentsPerProgram);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _isDisposed) == 1, this);
        await StopSegmentAsync();
        lock (_progressLock)
        {
            _elapsed = TimeSpan.Zero;
            _meters = 0;
            _calories = 0;
            _technique.Reset();
        }

        _segment = new CancellationTokenSource();
        ChangeReadiness(ErgReadiness.Preparing);
        _running = RowAsync([.. segments.Select(segment => segment.Target)], _segment.Token);
    }

    public IAsyncEnumerable<ErgSample> ReadSamplesAsync(CancellationToken cancellationToken)
    {
        return _samples.Reader.ReadAllAsync(cancellationToken);
    }

    public async Task<SegmentMeasurement> WaitForSegmentMeasurementAsync(CancellationToken cancellationToken)
    {
        return await _measurements.Reader.ReadAsync(cancellationToken);
    }

    public async Task<SegmentMeasurement?> TerminateSegmentAsync(CancellationToken cancellationToken)
    {
        await StopSegmentAsync();
        lock (_progressLock)
        {
            return _elapsed > TimeSpan.Zero ? Measure() : null;
        }
    }

    public async Task LeaveAsync(CancellationToken cancellationToken)
    {
        await StopSegmentAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _isDisposed, 1) == 1)
        {
            return;
        }

        await StopSegmentAsync();
        _samples.Writer.TryComplete();
        _measurements.Writer.TryComplete();
    }

    private async Task StopSegmentAsync()
    {
        if (_segment is null)
        {
            return;
        }

        await _segment.CancelAsync();
        try
        {
            await _running;
        }
        catch (OperationCanceledException)
        {
        }

        _segment.Dispose();
        _segment = null;
    }

    private void ChangeReadiness(ErgReadiness readiness)
    {
        Readiness = readiness;
        ReadinessChanged?.Invoke(this, readiness);
    }

    private async Task RowAsync(IReadOnlyList<SegmentTarget> targets, CancellationToken cancellationToken)
    {
        await Task.Delay(StartDelay, _timeProvider, cancellationToken);
        ChangeReadiness(ErgReadiness.Ready);
        foreach (SegmentTarget target in targets)
        {
            while (!await RowTickAsync(target, cancellationToken))
            {
            }
        }
    }

    /// <summary>One tick of rowing; true when it finishes the segment, which then starts the next one from zero.</summary>
    private async Task<bool> RowTickAsync(SegmentTarget target, CancellationToken cancellationToken)
    {
        await Task.Delay(Tick, _timeProvider, cancellationToken);
        lock (_progressLock)
        {
            Advance();
            if (!HasReached(target))
            {
                _samples.Writer.TryWrite(Sample());
                return false;
            }

            ClampTo(target);
            _samples.Writer.TryWrite(Sample());
            _measurements.Writer.TryWrite(Measure());
            _elapsed = TimeSpan.Zero;
            _meters = 0;
            _calories = 0;
            _technique.Reset();
            return true;
        }
    }

    private void Advance()
    {
        _elapsed += Tick;
        _meters += _athlete.MetersPerSecond * Tick.TotalSeconds;
        _calories += _athlete.CaloriesPerSecond * Tick.TotalSeconds;
    }

    private bool HasReached(SegmentTarget target)
    {
        return target switch
        {
            DistanceTarget distance => _meters >= distance.Distance.Meters,
            TimeTarget time => _elapsed >= time.Duration,
            CaloriesTarget calories => _calories >= calories.Calories,
            _ => throw new NotSupportedException($"A simulated machine cannot do a {target.GetType().Name}."),
        };
    }

    private void ClampTo(SegmentTarget target)
    {
        switch (target)
        {
            case DistanceTarget distance:
                _meters = distance.Distance.Meters;
                break;
            case CaloriesTarget calories:
                _calories = calories.Calories;
                break;
        }
    }

    private ErgSample Sample()
    {
        double speed = _elapsed > TimeSpan.Zero ? _meters / _elapsed.TotalSeconds : 0;
        int strokes = Strokes();
        if (strokes != _lastStroke)
        {
            _lastStroke = strokes;
            _stroke = SimulatedStroke();
            _curve = _stroke is null ? null : SimulatedCurve(strokes);
        }

        ErgSample sample = new(_elapsed, Distance.FromMeters((int)_meters), _athlete.StrokeRate, _athlete.Watts, _athlete.HeartRate, speed, (int)_calories)
        {
            StrokeCount = strokes,
            DragFactor = SimulatedDragFactor,
            Stroke = _stroke,
            ForceCurve = _curve,
        };
        _technique.Observe(sample.Stroke, sample.ForceCurve);
        return sample;
    }

    /// <summary>
    /// A believable drive on a rower or a ski: the work of each stroke spread over its length, peaking at about 1.7 times
    /// the average, the drive about a third of the stroke.
    /// </summary>
    private StrokeMetrics? SimulatedStroke()
    {
        if (Machine is not (MachineType.RowErg or MachineType.SkiErg) || _athlete.StrokeRate <= 0 || _elapsed <= TimeSpan.Zero)
        {
            return null;
        }

        double driveLength = Machine == MachineType.RowErg ? 1.42 : 1.05;
        double cycle = 60.0 / _athlete.StrokeRate;
        double averageNewtons = _athlete.Watts * cycle / driveLength;
        return new StrokeMetrics(driveLength, averageNewtons, averageNewtons * 1.7)
        {
            DriveTime = TimeSpan.FromSeconds(cycle * 0.34),
            RecoveryTime = TimeSpan.FromSeconds(cycle * 0.66),
            WorkJoules = _athlete.Watts * cycle,
        };
    }

    /// <summary>A rounded pull that peaks a little before the middle, a touch different each stroke.</summary>
    private static ForceCurve? SimulatedCurve(int stroke)
    {
        double lean = 0.42 + (0.04 * Math.Sin(stroke * 1.7));
        int[] points = [.. Enumerable.Range(0, 24).Select(index =>
        {
            double x = index / 23.0;
            double rise = x < lean ? Math.Sin(x / lean * Math.PI / 2) : Math.Cos((x - lean) / (1 - lean) * Math.PI / 2);
            return (int)Math.Round(4 + (180 * Math.Max(0, rise) * (1 - (0.15 * x))));
        })];
        points[^1] = 2;
        return ForceCurve.TryFrom(points);
    }

    private const int SimulatedDragFactor = 120;

    private int Strokes() => (int)(_elapsed.TotalMinutes * _athlete.StrokeRate);

    private SegmentMeasurement Measure()
    {
        return new SegmentMeasurement(
            Distance.FromMeters((int)_meters),
            _elapsed,
            (int)_calories,
            _athlete.StrokeRate,
            _athlete.Watts,
            _athlete.HeartRate)
        {
            Details = new SegmentDetails(Strokes(), _athlete.Watts, _athlete.HeartRate, SimulatedDragFactor, _technique.Result()),
        };
    }
}
