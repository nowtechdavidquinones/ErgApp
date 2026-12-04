using System.Threading.Channels;

using ErgApp.Application.Ergs;
using ErgApp.Concept2.Bluetooth;
using ErgApp.Concept2.Csafe;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Results;

using Microsoft.Extensions.Logging;

using Plugin.BLE.Abstractions.Contracts;

namespace ErgApp.Infrastructure.Bluetooth;

/// <summary>
/// A PM5 connected over Bluetooth, as the app sees it: samples to show, segments to program and measurements when
/// they finish. Split by what it does: this part holds its state and what the app calls; the messages the PM5 sends,
/// programming it, a lost link and the log each have their own part.
/// </summary>
public sealed partial class Pm5ErgConnection : IErgConnection
{
    private const int BufferedSamples = 32;
    private static readonly TimeSpan s_screenChangeTime = TimeSpan.FromSeconds(1);

    private readonly IAdapter _adapter;
    private readonly IDevice _device;
    private readonly Pm5Reconnection _reconnection;
    private readonly ILogger _logger;
    private readonly Pm5LiveSampleBuilder _sampleBuilder = new();
    private readonly Pm5SegmentMeasurementBuilder _measurementBuilder = new();
    private readonly Pm5IntervalTracker _intervals = new();
    private readonly Pm5SegmentDetailsRecorder _details = new();
    private readonly Pm5ForceCurveAssembler _forceCurves = new();
    private readonly Lock _messagesLock = new();
    private readonly Lock _stateLock = new();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Pm5ControlChannel _control;
    private readonly Channel<ErgSample> _samples = Channel.CreateBounded<ErgSample>(
        new BoundedChannelOptions(BufferedSamples) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
    private readonly Channel<SegmentMeasurement> _measurements = Channel.CreateUnbounded<SegmentMeasurement>(
        new UnboundedChannelOptions { SingleReader = true });

    private Pm5Characteristics _characteristics;
    private ErgConnectionState _state = ErgConnectionState.Connected;
    private TaskCompletionSource _connected = Connected();
    private Task? _reconnecting;
    private Pm5GeneralStatus? _latestGeneralStatus;
    private Pm5AdditionalStatus? _latestAdditionalStatus;
    private Pm5AdditionalStatus2? _latestAdditionalStatus2;
    private const int ProgrammingAttempts = 2;
    private readonly List<(Func<Pm5GeneralStatus, bool> Condition, TaskCompletionSource Matched)> _statusWaiters = [];
    private readonly Pm5ProgrammingOptions _programming;
    private bool _isClockSet;
    private (Pm5SegmentProgram Program, IReadOnlyList<ErgInterval> Segments)? _programmed;
    private int _readiness;
    private int _readinessGeneration;
    private int _commanding;
    private int _isRecovering;
    private bool _hasSegmentInProgress;
    private bool _closesOnFinishedStatus;
    private Pm5EndOfWorkoutSummary? _lastSummary;
    private int _isDisposed;

    internal Pm5ErgConnection(
        IAdapter adapter,
        IDevice device,
        string serialNumber,
        MachineType machine,
        Pm5Characteristics characteristics,
        Pm5Reconnection reconnection,
        ILogger logger,
        Pm5ProgrammingOptions? programming = null)
    {
        _programming = programming ?? Pm5ProgrammingOptions.Default;
        _adapter = adapter;
        _device = device;
        _characteristics = characteristics;
        _reconnection = reconnection;
        _logger = logger;
        SerialNumber = serialNumber;
        Machine = machine;
        _control = new Pm5ControlChannel(serialNumber, TimeProvider.System, logger);
    }

    public event EventHandler<ErgReadiness>? ReadinessChanged;

    public event EventHandler? RestStarted;

    public string SerialNumber { get; }

    public MachineType Machine { get; }

    public ErgReadiness Readiness => (ErgReadiness)Volatile.Read(ref _readiness);

    public ErgConnectionState State
    {
        get
        {
            lock (_stateLock)
            {
                return _state;
            }
        }
    }

    public event EventHandler<ErgConnectionState>? StateChanged;

    public IAsyncEnumerable<ErgSample> ReadSamplesAsync(CancellationToken cancellationToken)
    {
        return _samples.Reader.ReadAllAsync(cancellationToken);
    }

    /// <summary>Variable intervals are followed through the split/interval data, so they need the PM5 to send it.</summary>
    public int MaximumSegmentsPerProgram
    {
        get
        {
            lock (_stateLock)
            {
                return _characteristics.CanFollowIntervals ? Pm5SegmentProgram.MaximumSegments : 1;
            }
        }
    }

    public async Task ProgramSegmentsAsync(IReadOnlyList<ErgInterval> segments, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _isDisposed) == 1, this);
        ArgumentNullException.ThrowIfNull(segments);
        if (segments.Count > MaximumSegmentsPerProgram)
        {
            throw new ArgumentOutOfRangeException(nameof(segments), segments.Count, $"PM5 {SerialNumber} takes at most {MaximumSegmentsPerProgram} segments in one program.");
        }

        Pm5SegmentProgram program = Pm5SegmentProgram.For(segments, Machine);
        Interlocked.Increment(ref _commanding);
        try
        {
            ForgetReadiness(ErgReadiness.Preparing);
            bool isFirstProgram = !_isClockSet;
            if (isFirstProgram)
            {
                await WriteControlAsync(Pm5WorkoutProgram.SetDateTime(_reconnection.TimeProvider.GetLocalNow().DateTime), cancellationToken);
                _isClockSet = true;
            }

            bool canCheck = LatestGeneralStatus() is not null;
            if (canCheck)
            {
                // At the start the athlete must let the monitor stand still; between segments they keep moving, so only the finished workout is ended.
                await GetMonitorReadyAsync(waitForStillFlywheel: isFirstProgram, cancellationToken);
            }

            lock (_messagesLock)
            {
                _programmed = (program, segments);
            }

            if (await ProgramAndConfirmAsync(program, segments, canCheck, cancellationToken))
            {
                return;
            }

            lock (_messagesLock)
            {
                _hasSegmentInProgress = false;
                _programmed = null;
                _intervals.Stop();
            }

            ForgetReadiness(ErgReadiness.Idle);
            throw new Pm5ProtocolException($"PM5 {SerialNumber} did not take the workout: it is still in {LatestGeneralStatus()?.WorkoutType}.");
        }
        finally
        {
            Interlocked.Decrement(ref _commanding);
        }
    }

    public async Task<SegmentMeasurement> WaitForSegmentMeasurementAsync(CancellationToken cancellationToken)
    {
        while (await _measurements.Reader.WaitToReadAsync(cancellationToken))
        {
            if (_measurements.Reader.TryRead(out SegmentMeasurement? measurement))
            {
                return measurement;
            }
        }

        throw new ObjectDisposedException(nameof(Pm5ErgConnection));
    }

    public async Task<SegmentMeasurement?> TerminateSegmentAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _isDisposed) == 1, this);
        await WaitUntilConnectedAsync(cancellationToken);
        SegmentMeasurement? partial;
        lock (_messagesLock)
        {
            _hasSegmentInProgress = false;
            _programmed = null;
            partial = MeasureSegmentSoFar() is SegmentMeasurement soFar ? _details.Complete(soFar) : null;
            _intervals.Stop();
        }

        ForgetReadiness(ErgReadiness.Idle);
        Interlocked.Increment(ref _commanding);
        try
        {
            await WriteControlAsync(Pm5WorkoutProgram.Terminate(), cancellationToken);
        }
        finally
        {
            Interlocked.Decrement(ref _commanding);
        }

        return partial;
    }

    public async Task LeaveAsync(CancellationToken cancellationToken)
    {
        if (Volatile.Read(ref _isDisposed) == 1 || State != ErgConnectionState.Connected)
        {
            return;
        }

        lock (_messagesLock)
        {
            _hasSegmentInProgress = false;
            _programmed = null;
            _intervals.Stop();
        }

        ForgetReadiness(ErgReadiness.Idle);
        Interlocked.Increment(ref _commanding);
        try
        {
            if (LatestGeneralStatus() is { WorkoutState: not Pm5WorkoutState.WaitToBegin })
            {
                await EndCurrentWorkoutAsync(cancellationToken);
            }

            await WriteControlAsync(Pm5WorkoutProgram.MainScreen(), cancellationToken);
            LogLeft(_logger, SerialNumber);
        }
        finally
        {
            Interlocked.Decrement(ref _commanding);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _isDisposed, 1) == 1)
        {
            return;
        }

        _adapter.DeviceConnectionLost -= OnDeviceConnectionLost;
        await _lifetime.CancelAsync();
        Task? reconnecting;
        lock (_stateLock)
        {
            reconnecting = _reconnecting;
        }

        if (reconnecting is not null)
        {
            await reconnecting;
        }

        Pm5Characteristics characteristics;
        lock (_stateLock)
        {
            characteristics = _characteristics;
        }

        foreach (ICharacteristic characteristic in characteristics.Notifying)
        {
            characteristic.ValueUpdated -= OnValueUpdated;
            await RunSafelyAsync(() => characteristic.StopUpdatesAsync(CancellationToken.None), "stop updates");
        }

        await RunSafelyAsync(() => _adapter.DisconnectDeviceAsync(_device, CancellationToken.None), "disconnect");
        _samples.Writer.TryComplete();
        _measurements.Writer.TryComplete();
        EndConnection(new ObjectDisposedException(nameof(Pm5ErgConnection)));
        _control.Dispose();
        _lifetime.Dispose();
    }

    internal async Task StartAsync(CancellationToken cancellationToken)
    {
        _adapter.DeviceConnectionLost += OnDeviceConnectionLost;
        await SubscribeAsync(_characteristics, cancellationToken);
    }

    private static TaskCompletionSource Connected()
    {
        TaskCompletionSource connected = new(TaskCreationOptions.RunContinuationsAsynchronously);
        connected.SetResult();
        return connected;
    }

    private async Task SubscribeAsync(Pm5Characteristics characteristics, CancellationToken cancellationToken)
    {
        foreach (ICharacteristic characteristic in characteristics.Notifying)
        {
            characteristic.ValueUpdated += OnValueUpdated;
            await characteristic.StartUpdatesAsync(cancellationToken);
        }
    }

    private void Unsubscribe(Pm5Characteristics characteristics)
    {
        foreach (ICharacteristic characteristic in characteristics.Notifying)
        {
            characteristic.ValueUpdated -= OnValueUpdated;
        }
    }

    private async Task<Pm5Characteristics> WaitUntilConnectedAsync(CancellationToken cancellationToken)
    {
        Task connected;
        lock (_stateLock)
        {
            connected = _connected.Task;
        }

        await connected.WaitAsync(cancellationToken);
        lock (_stateLock)
        {
            return _characteristics;
        }
    }

    /// <summary>The link may already be back by the time a failed write is looked at; a newer link means it was the drop that broke it.</summary>
    private bool IsReplaced(Pm5Characteristics characteristics)
    {
        lock (_stateLock)
        {
            return !ReferenceEquals(_characteristics, characteristics);
        }
    }

    private async Task WriteControlAsync(byte[] frame, CancellationToken cancellationToken)
    {
        while (true)
        {
            Pm5Characteristics characteristics = await WaitUntilConnectedAsync(cancellationToken);
            try
            {
                LogFrameSent(_logger, SerialNumber, new Pm5Bytes(frame));
                await _control.SendAsync(characteristics.ControlReceive, frame, expectsAnswer: characteristics.ControlTransmit is not null, cancellationToken);
                return;
            }
            catch (Exception exception) when (exception is not OperationCanceledException && (State == ErgConnectionState.Reconnecting || IsReplaced(characteristics)))
            {
                LogWriteInterrupted(_logger, SerialNumber, exception);
            }
        }
    }

    private async Task RunSafelyAsync(Func<Task> action, string step)
    {
        try
        {
            await action();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogCloseStepFailed(_logger, step, SerialNumber, exception);
        }
    }
}
