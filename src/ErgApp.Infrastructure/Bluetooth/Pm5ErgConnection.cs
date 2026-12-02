using System.Threading.Channels;

using ErgApp.Application.Ergs;
using ErgApp.Concept2.Bluetooth;
using ErgApp.Concept2.Csafe;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

using Microsoft.Extensions.Logging;

using Plugin.BLE.Abstractions.Contracts;
using Plugin.BLE.Abstractions.EventArgs;

namespace ErgApp.Infrastructure.Bluetooth;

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

    private void OnValueUpdated(object? sender, CharacteristicUpdatedEventArgs args)
    {
        try
        {
            byte[] payload = args.Characteristic.Value ?? [];
            LogMessageReceived(_logger, SerialNumber, new Pm5CharacteristicName(args.Characteristic.Id), new Pm5Bytes(payload));
            HandleMessage(args.Characteristic.Id, payload);
        }
        catch (Pm5ProtocolException exception)
        {
            LogMalformedMessage(_logger, args.Characteristic.Id, SerialNumber, exception);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // A message the PM5 sends must never close the app: it is noted and the next messages go on.
            LogUnusableMessage(_logger, args.Characteristic.Id, SerialNumber, exception);
        }
    }

    private void OnDeviceConnectionLost(object? sender, DeviceErrorEventArgs args)
    {
        if (args.Device?.Id != _device.Id)
        {
            return;
        }

        Pm5Characteristics lost;
        lock (_stateLock)
        {
            if (Volatile.Read(ref _isDisposed) == 1 || _state != ErgConnectionState.Connected)
            {
                return;
            }

            _state = ErgConnectionState.Reconnecting;
            _connected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            lost = _characteristics;
        }

        LogConnectionLost(_logger, SerialNumber);
        Unsubscribe(lost);
        StateChanged?.Invoke(this, ErgConnectionState.Reconnecting);
        lock (_stateLock)
        {
            if (Volatile.Read(ref _isDisposed) == 0)
            {
                CancellationToken lifetime = _lifetime.Token;
                _reconnecting = Task.Run(() => ReconnectAsync(lifetime), CancellationToken.None);
            }
        }
    }

    private async Task ReconnectAsync(CancellationToken lifetime)
    {
        Pm5ReconnectionOptions options = _reconnection.Options;
        for (int attempt = 1; attempt <= options.MaxAttempts || HasSegmentInProgress(); attempt++)
        {
            try
            {
                if (attempt > 1)
                {
                    await Task.Delay(options.DelayBetweenAttempts, _reconnection.TimeProvider, lifetime);
                }

                using CancellationTokenSource attemptTimeout = new(options.AttemptTimeout, _reconnection.TimeProvider);
                using CancellationTokenSource attemptToken = CancellationTokenSource.CreateLinkedTokenSource(lifetime, attemptTimeout.Token);
                await ReconnectOnceAsync(attemptToken.Token);
                LogReconnected(_logger, SerialNumber, attempt);
                StateChanged?.Invoke(this, ErgConnectionState.Connected);
                return;
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                LogReconnectionAttemptFailed(_logger, SerialNumber, attempt, options.MaxAttempts, exception);
            }
        }

        GiveUp();
    }

    private async Task ReconnectOnceAsync(CancellationToken cancellationToken)
    {
        Pm5Characteristics characteristics = await _reconnection.ReconnectAsync(cancellationToken);
        try
        {
            await SubscribeAsync(characteristics, cancellationToken);
            await RecoverSegmentAsync(characteristics, cancellationToken);
            lock (_stateLock)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _characteristics = characteristics;
                _state = ErgConnectionState.Connected;
                _connected.TrySetResult();
            }
        }
        catch
        {
            Unsubscribe(characteristics);
            throw;
        }
    }

    private async Task RecoverSegmentAsync(Pm5Characteristics characteristics, CancellationToken cancellationToken)
    {
        lock (_messagesLock)
        {
            if (!_hasSegmentInProgress)
            {
                return;
            }
        }

        if (!characteristics.AdditionalStatus2.CanRead || !characteristics.AdditionalStatus.CanRead || !characteristics.GeneralStatus.CanRead)
        {
            lock (_messagesLock)
            {
                _closesOnFinishedStatus = true;
            }

            LogCannotRecoverByReading(_logger, SerialNumber);
            return;
        }

        (byte[] additionalStatus2, _) = await characteristics.AdditionalStatus2.ReadAsync(cancellationToken);
        (byte[] additionalStatus, _) = await characteristics.AdditionalStatus.ReadAsync(cancellationToken);
        (byte[] generalStatus, _) = await characteristics.GeneralStatus.ReadAsync(cancellationToken);
        Pm5AdditionalStatus2 latestAdditionalStatus2 = Pm5AdditionalStatus2.Parse(additionalStatus2);
        Pm5AdditionalStatus latestAdditionalStatus = Pm5AdditionalStatus.Parse(additionalStatus);
        Pm5GeneralStatus latestGeneralStatus = Pm5GeneralStatus.Parse(generalStatus);

        lock (_messagesLock)
        {
            _latestAdditionalStatus2 = latestAdditionalStatus2;
            _measurementBuilder.Apply(latestAdditionalStatus2);
            _latestAdditionalStatus = latestAdditionalStatus;
            _latestGeneralStatus = latestGeneralStatus;
            if (!_hasSegmentInProgress || !HasFinished(latestGeneralStatus.WorkoutState) || !CloseFinishedWorkout())
            {
                return;
            }
        }

        LogSegmentFinishedWhileDisconnected(_logger, SerialNumber);
    }

    private static bool HasFinished(Pm5WorkoutState workoutState)
    {
        return workoutState is Pm5WorkoutState.WorkoutEnd or Pm5WorkoutState.Terminate or Pm5WorkoutState.WorkoutLogged;
    }

    private void GiveUp()
    {
        LogReconnectionAbandoned(_logger, SerialNumber);
        ErgConnectionLostException connectionLost = new(Machine, SerialNumber);

        // Disconnected first: whoever reads the samples' end must already see the connection as lost.
        EndConnection(connectionLost);
        _samples.Writer.TryComplete(connectionLost);
        _measurements.Writer.TryComplete(connectionLost);
    }

    private void EndConnection(Exception reason)
    {
        lock (_stateLock)
        {
            _state = ErgConnectionState.Disconnected;
            if (_connected.TrySetException(reason))
            {
                _ = _connected.Task.Exception;
            }
        }

        StateChanged?.Invoke(this, ErgConnectionState.Disconnected);
    }

    private void HandleMessage(Guid characteristicId, byte[] payload)
    {
        lock (_messagesLock)
        {
            if (characteristicId == Pm5Uuids.ControlTransmit)
            {
                _control.OnTransmitted(payload);
                return;
            }

            if (characteristicId == Pm5Uuids.EndOfWorkoutSummary)
            {
                HandleSummary(Pm5EndOfWorkoutSummary.Parse(payload));
                return;
            }

            if (characteristicId == Pm5Uuids.SplitIntervalData)
            {
                Pm5SplitIntervalData split = Pm5SplitIntervalData.Parse(payload);
                if (_hasSegmentInProgress && !_intervals.IsFollowing)
                {
                    _details.OnSplit(split);
                }

                DeliverIntervals(_intervals.OnSplit(split, Latest()));
                return;
            }

            if (characteristicId == Pm5Uuids.AdditionalSplitIntervalData)
            {
                Pm5AdditionalSplitIntervalData additionalSplit = Pm5AdditionalSplitIntervalData.Parse(payload);
                if (_hasSegmentInProgress && !_intervals.IsFollowing)
                {
                    _details.OnAdditionalSplit(additionalSplit);
                }

                DeliverIntervals(_intervals.OnAdditionalSplit(additionalSplit, Latest()));
                return;
            }

            if (characteristicId == Pm5Uuids.AdditionalStatus2)
            {
                _latestAdditionalStatus2 = Pm5AdditionalStatus2.Parse(payload);
                _measurementBuilder.Apply(_latestAdditionalStatus2);
                if (_sampleBuilder.Apply(_latestAdditionalStatus2) is ErgSample withCalories && _intervals.InCurrentInterval(withCalories) is ErgSample shownWithCalories)
                {
                    Show(shownWithCalories);
                }

                return;
            }

            ErgSample? sample = BuildSample(characteristicId, payload);
            if (sample is not null && _intervals.InCurrentInterval(sample) is ErgSample shown)
            {
                Show(shown);
            }
        }
    }

    /// <summary>
    /// While a segment is programmed or running the PM5 keeps counting on its own, so the link is retried until it comes back
    /// or the workout is cancelled; without a segment the attempts are limited.
    /// </summary>
    private bool HasSegmentInProgress()
    {
        lock (_messagesLock)
        {
            return _hasSegmentInProgress;
        }
    }

    /// <summary>Writes the program and checks on the status that the PM5 took it; once taken, it is ready after the settle time.</summary>
    private async Task<bool> ProgramAndConfirmAsync(Pm5SegmentProgram program, IReadOnlyList<ErgInterval> segments, bool canCheck, CancellationToken cancellationToken)
    {
        Pm5WorkoutType expectedType = program.ExpectedType;
        for (int attempt = 1; attempt <= ProgrammingAttempts; attempt++)
        {
            LogProgramming(_logger, SerialNumber, expectedType, segments.Count);
            foreach (byte[] frame in program.Frames)
            {
                await WriteControlAsync(frame, cancellationToken);
            }

            lock (_messagesLock)
            {
                _hasSegmentInProgress = true;
                _closesOnFinishedStatus = false;
                _details.Reset();
                if (program.IsVariableInterval)
                {
                    _intervals.Follow(segments);
                }
                else
                {
                    _intervals.Stop();
                }
            }

            if (!canCheck || await WaitForStatusAsync(status => status.WorkoutType == expectedType, _programming.AcceptTimeout, cancellationToken))
            {
                LogSegmentAccepted(_logger, SerialNumber, expectedType);
                BecomeReadyAfterSettling();
                return true;
            }

            LogSegmentNotAccepted(_logger, SerialNumber, LatestGeneralStatus()?.WorkoutType, attempt);
            await EndCurrentWorkoutAsync(cancellationToken);
        }

        return false;
    }

    private void BecomeReadyAfterSettling()
    {
        int generation = ForgetReadiness(ErgReadiness.Preparing);
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(_programming.SettleTime, TimeProvider.System, _lifetime.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (Volatile.Read(ref _readinessGeneration) == generation && HasSegmentInProgress())
            {
                ChangeReadiness(ErgReadiness.Ready);
            }
        });
    }

    /// <summary>Moves to a new readiness and invalidates any pending «ready» from an earlier program.</summary>
    private int ForgetReadiness(ErgReadiness readiness)
    {
        int generation = Interlocked.Increment(ref _readinessGeneration);
        ChangeReadiness(readiness);
        return generation;
    }

    private void ChangeReadiness(ErgReadiness readiness)
    {
        if ((ErgReadiness)Interlocked.Exchange(ref _readiness, (int)readiness) != readiness)
        {
            ReadinessChanged?.Invoke(this, readiness);
        }
    }

    /// <summary>The PM5 went back to Just Row with our piece pending (the athlete started before it was set up): stop, then program it again.</summary>
    private void NoticeDroppedWorkout(Pm5GeneralStatus status)
    {
        if (!_hasSegmentInProgress
            || _programmed is null
            || Volatile.Read(ref _commanding) > 0
            || status.WorkoutType is not (Pm5WorkoutType.JustRowNoSplits or Pm5WorkoutType.JustRowSplits)
            || Interlocked.CompareExchange(ref _isRecovering, 1, 0) != 0)
        {
            return;
        }

        LogWorkoutDropped(_logger, SerialNumber, status.WorkoutType);
        _ = Task.Run(RecoverDroppedWorkoutAsync);
    }

    private async Task RecoverDroppedWorkoutAsync()
    {
        CancellationToken lifetime = _lifetime.Token;
        Interlocked.Increment(ref _commanding);
        try
        {
            ForgetReadiness(ErgReadiness.StopToReprogram);
            bool tried = false;
            while (HasSegmentInProgress())
            {
                if (tried)
                {
                    // The monitor did not take it: it is probably on a screen of its own, such as the calibration.
                    // Every command would interrupt that screen, so nothing is sent until the athlete is done there
                    // and moves the machine again; then it is programmed once the machine stops.
                    ForgetReadiness(ErgReadiness.FinishOnMonitor);
                    LogWaitingForMonitor(_logger, SerialNumber);
                    await WaitForStatusAsync(status => status.RowingState != Pm5RowingState.Inactive, Timeout.InfiniteTimeSpan, lifetime);
                    ForgetReadiness(ErgReadiness.StopToReprogram);
                }

                await WaitForStatusAsync(status => status.RowingState == Pm5RowingState.Inactive, Timeout.InfiniteTimeSpan, lifetime);
                tried = true;
                (Pm5SegmentProgram Program, IReadOnlyList<ErgInterval> Segments)? programmed;
                lock (_messagesLock)
                {
                    programmed = _hasSegmentInProgress ? _programmed : null;
                }

                if (programmed is not (Pm5SegmentProgram program, IReadOnlyList<ErgInterval> segments))
                {
                    return;
                }

                ForgetReadiness(ErgReadiness.Preparing);
                await GetMonitorReadyAsync(waitForStillFlywheel: false, lifetime);
                if (await ProgramAndConfirmAsync(program, segments, canCheck: true, lifetime))
                {
                    LogWorkoutReprogrammed(_logger, SerialNumber);
                    return;
                }

                ForgetReadiness(ErgReadiness.StopToReprogram);
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogReprogrammingFailed(_logger, SerialNumber, exception);
        }
        finally
        {
            Interlocked.Decrement(ref _commanding);
            Volatile.Write(ref _isRecovering, 0);
        }
    }

    private Pm5GeneralStatus? LatestGeneralStatus()
    {
        lock (_messagesLock)
        {
            return _latestGeneralStatus;
        }
    }

    /// <summary>Like Concept2's own state transitions: a finished workout needs a terminate, and a spinning flywheel must stop before a workout is programmed.</summary>
    private async Task GetMonitorReadyAsync(bool waitForStillFlywheel, CancellationToken cancellationToken)
    {
        Pm5GeneralStatus status = LatestGeneralStatus()!;
        if (status.WorkoutState != Pm5WorkoutState.WaitToBegin)
        {
            LogEndingPreviousWorkout(_logger, SerialNumber, status.WorkoutState);
            await EndCurrentWorkoutAsync(cancellationToken);
        }

        if (waitForStillFlywheel && !await WaitForStatusAsync(IsIdle, _programming.IdleTimeout, cancellationToken))
        {
            LogMonitorNotIdle(_logger, SerialNumber, LatestGeneralStatus()?.RowingState, LatestGeneralStatus()?.WorkoutState);
        }
    }

    private async Task EndCurrentWorkoutAsync(CancellationToken cancellationToken)
    {
        await WriteControlAsync(Pm5WorkoutProgram.Terminate(), cancellationToken);
        await Task.Delay(s_screenChangeTime, TimeProvider.System, cancellationToken);
    }

    private static bool IsIdle(Pm5GeneralStatus status) => status.RowingState == Pm5RowingState.Inactive && status.WorkoutState == Pm5WorkoutState.WaitToBegin;

    private async Task<bool> WaitForStatusAsync(Func<Pm5GeneralStatus, bool> condition, TimeSpan timeout, CancellationToken cancellationToken)
    {
        TaskCompletionSource matched = new(TaskCreationOptions.RunContinuationsAsynchronously);
        (Func<Pm5GeneralStatus, bool> Condition, TaskCompletionSource Matched) waiter = (condition, matched);
        lock (_messagesLock)
        {
            if (_latestGeneralStatus is not null && condition(_latestGeneralStatus))
            {
                return true;
            }

            _statusWaiters.Add(waiter);
        }

        try
        {
            await matched.Task.WaitAsync(timeout, TimeProvider.System, cancellationToken);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
        finally
        {
            lock (_messagesLock)
            {
                _statusWaiters.Remove(waiter);
            }
        }
    }

    private void ReleaseStatusWaiters(Pm5GeneralStatus status)
    {
        foreach ((Func<Pm5GeneralStatus, bool> condition, TaskCompletionSource matched) in _statusWaiters)
        {
            if (condition(status))
            {
                matched.TrySetResult();
            }
        }
    }

    private void HandleSummary(Pm5EndOfWorkoutSummary summary)
    {
        // A minute after a workout the PM5 sends its summary again with the recovery heart rate; same workout, same numbers.
        bool isRepeated = _lastSummary is not null
            && summary.LogEntry == _lastSummary.LogEntry
            && summary.ElapsedTime == _lastSummary.ElapsedTime
            && summary.DistanceMeters.Equals(_lastSummary.DistanceMeters);
        _lastSummary = summary;
        if (!_hasSegmentInProgress || isRepeated)
        {
            LogSummaryIgnored(_logger, SerialNumber);
            return;
        }

        if (_intervals.IsFollowing)
        {
            DeliverIntervals(_intervals.OnWorkoutEnd(summary, Latest()));
            return;
        }

        FinishPiece();
        _measurements.Writer.TryWrite(_details.Complete(_measurementBuilder.Complete(summary), summary));
    }

    private void DeliverIntervals(IReadOnlyList<SegmentMeasurement> closed)
    {
        foreach (SegmentMeasurement measurement in closed)
        {
            _measurements.Writer.TryWrite(_details.Complete(measurement));
        }

        if (closed.Count > 0)
        {
            LogIntervalsClosed(_logger, SerialNumber, closed.Count, _intervals.Remaining);
        }

        if (closed.Count > 0 && !_intervals.IsFollowing)
        {
            FinishPiece();
        }
    }

    private void FinishPiece()
    {
        _hasSegmentInProgress = false;
        _closesOnFinishedStatus = false;
        _programmed = null;
        _intervals.Stop();
        ForgetReadiness(ErgReadiness.Idle);
    }

    /// <summary>Closes what is left of a workout the PM5 ended while the link was down; true when something was closed.</summary>
    private bool CloseFinishedWorkout()
    {
        if (_intervals.IsFollowing)
        {
            DeliverIntervals(_intervals.OnWorkoutEnd(summary: null, Latest()));
            return true;
        }

        if (MeasureSegmentSoFar() is not SegmentMeasurement finished)
        {
            return false;
        }

        _hasSegmentInProgress = false;
        _closesOnFinishedStatus = false;
        _measurements.Writer.TryWrite(_details.Complete(finished));
        return true;
    }

    private void Show(ErgSample sample)
    {
        if (_hasSegmentInProgress)
        {
            _details.Observe(sample);
        }

        _samples.Writer.TryWrite(sample);
    }

    private Pm5Latest Latest() => new(_latestGeneralStatus, _latestAdditionalStatus, _latestAdditionalStatus2);

    private ErgSample? BuildSample(Guid characteristicId, byte[] payload)
    {
        if (characteristicId == Pm5Uuids.GeneralStatus)
        {
            _latestGeneralStatus = Pm5GeneralStatus.Parse(payload);
            _intervals.OnGeneralStatus(_latestGeneralStatus, _latestAdditionalStatus2);
            ReleaseStatusWaiters(_latestGeneralStatus);
            NoticeDroppedWorkout(_latestGeneralStatus);
            CloseSegmentFinishedWhileDisconnected();
            return _sampleBuilder.Apply(_latestGeneralStatus);
        }

        if (characteristicId == Pm5Uuids.AdditionalStatus)
        {
            _latestAdditionalStatus = Pm5AdditionalStatus.Parse(payload);
            return _sampleBuilder.Apply(_latestAdditionalStatus);
        }

        if (characteristicId == Pm5Uuids.AdditionalStrokeData)
        {
            return _sampleBuilder.Apply(Pm5AdditionalStrokeData.Parse(payload));
        }

        if (characteristicId == Pm5Uuids.StrokeData)
        {
            return _sampleBuilder.Apply(Pm5StrokeData.Parse(payload));
        }

        return null;
    }

    private void CloseSegmentFinishedWhileDisconnected()
    {
        if (!_closesOnFinishedStatus || !_hasSegmentInProgress || !HasFinished(_latestGeneralStatus!.WorkoutState) || !CloseFinishedWorkout())
        {
            return;
        }

        LogSegmentFinishedWhileDisconnected(_logger, SerialNumber);
    }

    private SegmentMeasurement? MeasureSegmentSoFar()
    {
        if (_intervals.IsFollowing)
        {
            return _latestGeneralStatus is { WorkoutState: not Pm5WorkoutState.WaitToBegin } ? _intervals.CurrentIntervalSoFar(Latest()) : null;
        }

        if (_latestGeneralStatus is null
            || _latestGeneralStatus.WorkoutState == Pm5WorkoutState.WaitToBegin
            || _latestGeneralStatus.ElapsedTime <= TimeSpan.Zero)
        {
            return null;
        }

        return new SegmentMeasurement(
            Distance.FromMeters((int)Math.Floor(_latestGeneralStatus.DistanceMeters)),
            _latestGeneralStatus.ElapsedTime,
            _latestAdditionalStatus2?.TotalCalories ?? 0,
            _latestAdditionalStatus?.StrokeRate ?? 0,
            _latestAdditionalStatus2?.AveragePowerWatts ?? 0,
            _latestAdditionalStatus?.HeartRate);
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ignored a malformed message {CharacteristicId} from PM5 {SerialNumber}.")]
    private static partial void LogMalformedMessage(ILogger logger, Guid characteristicId, string serialNumber, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not {Step} while closing PM5 {SerialNumber}.")]
    private static partial void LogCloseStepFailed(ILogger logger, string step, string serialNumber, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Lost the Bluetooth link with PM5 {SerialNumber}; reconnecting.")]
    private static partial void LogConnectionLost(ILogger logger, string serialNumber);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reconnection attempt {Attempt} to PM5 {SerialNumber} failed (limit {MaxAttempts} when no segment is waiting).")]
    private static partial void LogReconnectionAttemptFailed(ILogger logger, string serialNumber, int attempt, int maxAttempts, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Reconnected to PM5 {SerialNumber} at attempt {Attempt}.")]
    private static partial void LogReconnected(ILogger logger, string serialNumber, int attempt);

    [LoggerMessage(Level = LogLevel.Information, Message = "PM5 {SerialNumber} finished its segment while disconnected; closed it with its last status.")]
    private static partial void LogSegmentFinishedWhileDisconnected(ILogger logger, string serialNumber);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A command to PM5 {SerialNumber} was cut by a lost link; it will be sent again after reconnecting.")]
    private static partial void LogWriteInterrupted(ILogger logger, string serialNumber, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "PM5 {SerialNumber} cannot be read directly; the segment goes on with its next messages.")]
    private static partial void LogCannotRecoverByReading(ILogger logger, string serialNumber);

    [LoggerMessage(Level = LogLevel.Information, Message = "PM5 {SerialNumber} is still in workout state {State}; ending it before programming.")]
    private static partial void LogEndingPreviousWorkout(ILogger logger, string serialNumber, Pm5WorkoutState state);

    [LoggerMessage(Level = LogLevel.Information, Message = "Ignored an end-of-workout summary from PM5 {SerialNumber}: no segment was waiting for it or it repeats the last one.")]
    private static partial void LogSummaryIgnored(ILogger logger, string serialNumber);

    [LoggerMessage(Level = LogLevel.Information, Message = "PM5 {SerialNumber} took the workout ({WorkoutType}).")]
    private static partial void LogSegmentAccepted(ILogger logger, string serialNumber, Pm5WorkoutType workoutType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "PM5 {SerialNumber} did not take the workout (still {WorkoutType}) on attempt {Attempt}.")]
    private static partial void LogSegmentNotAccepted(ILogger logger, string serialNumber, Pm5WorkoutType? workoutType, int attempt);

    [LoggerMessage(Level = LogLevel.Warning, Message = "PM5 {SerialNumber} is not idle yet (rowing {RowingState}, workout {WorkoutState}); programming anyway.")]
    private static partial void LogMonitorNotIdle(ILogger logger, string serialNumber, Pm5RowingState? rowingState, Pm5WorkoutState? workoutState);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not use message {CharacteristicId} from PM5 {SerialNumber}; it is ignored.")]
    private static partial void LogUnusableMessage(ILogger logger, Guid characteristicId, string serialNumber, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Programming a {WorkoutType} of {Segments} segment(s) on PM5 {SerialNumber}.")]
    private static partial void LogProgramming(ILogger logger, string serialNumber, Pm5WorkoutType workoutType, int segments);

    [LoggerMessage(Level = LogLevel.Information, Message = "PM5 {SerialNumber} closed {Count} interval(s); {Remaining} still to go.")]
    private static partial void LogIntervalsClosed(ILogger logger, string serialNumber, int count, int remaining);

    [LoggerMessage(Level = LogLevel.Warning, Message = "PM5 {SerialNumber} did not take the workout again; waiting, without sending anything, until the athlete moves it.")]
    private static partial void LogWaitingForMonitor(ILogger logger, string serialNumber);

    [LoggerMessage(Level = LogLevel.Warning, Message = "PM5 {SerialNumber} dropped the programmed workout (now {WorkoutType}); it will be programmed again once the flywheel stops.")]
    private static partial void LogWorkoutDropped(ILogger logger, string serialNumber, Pm5WorkoutType workoutType);

    [LoggerMessage(Level = LogLevel.Information, Message = "PM5 {SerialNumber} is back on its main screen.")]
    private static partial void LogLeft(ILogger logger, string serialNumber);

    [LoggerMessage(Level = LogLevel.Information, Message = "PM5 {SerialNumber} has the workout again.")]
    private static partial void LogWorkoutReprogrammed(ILogger logger, string serialNumber);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not program PM5 {SerialNumber} again after it dropped the workout.")]
    private static partial void LogReprogrammingFailed(ILogger logger, string serialNumber, Exception exception);

    [LoggerMessage(Level = LogLevel.Debug, Message = "→ PM5 {SerialNumber}: {Frame}")]
    private static partial void LogFrameSent(ILogger logger, string serialNumber, Pm5Bytes frame);

    [LoggerMessage(Level = LogLevel.Debug, Message = "← PM5 {SerialNumber} {Characteristic}: {Payload}")]
    private static partial void LogMessageReceived(ILogger logger, string serialNumber, Pm5CharacteristicName characteristic, Pm5Bytes payload);

    [LoggerMessage(Level = LogLevel.Error, Message = "Gave up reconnecting to PM5 {SerialNumber}.")]
    private static partial void LogReconnectionAbandoned(ILogger logger, string serialNumber);
}
