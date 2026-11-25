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
        ILogger logger)
    {
        _adapter = adapter;
        _device = device;
        _characteristics = characteristics;
        _reconnection = reconnection;
        _logger = logger;
        SerialNumber = serialNumber;
        Machine = machine;
        _control = new Pm5ControlChannel(serialNumber, TimeProvider.System, logger);
    }

    public string SerialNumber { get; }

    public MachineType Machine { get; }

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

    public async Task ProgramSegmentAsync(SegmentTarget target, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _isDisposed) == 1, this);
        byte[] frame = Pm5SegmentProgram.For(target, Machine);
        Pm5WorkoutState? workoutState;
        lock (_messagesLock)
        {
            workoutState = _latestGeneralStatus?.WorkoutState;
        }

        if (workoutState is Pm5WorkoutState state and not Pm5WorkoutState.WaitToBegin)
        {
            LogEndingPreviousWorkout(_logger, SerialNumber, state);
            await WriteControlAsync(Pm5WorkoutProgram.Terminate(), cancellationToken);
            await Task.Delay(s_screenChangeTime, TimeProvider.System, cancellationToken);
        }

        LogProgrammingSegment(_logger, SerialNumber, target);
        await WriteControlAsync(frame, cancellationToken);
        lock (_messagesLock)
        {
            _hasSegmentInProgress = true;
            _closesOnFinishedStatus = false;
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
            partial = MeasureSegmentSoFar();
        }

        await WriteControlAsync(Pm5WorkoutProgram.Terminate(), cancellationToken);
        return partial;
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
            catch (Exception exception) when (exception is not OperationCanceledException && State == ErgConnectionState.Reconnecting)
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
        for (int attempt = 1; attempt <= options.MaxAttempts; attempt++)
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
            if (!_hasSegmentInProgress || !HasFinished(latestGeneralStatus.WorkoutState) || MeasureSegmentSoFar() is not SegmentMeasurement finished)
            {
                return;
            }

            _hasSegmentInProgress = false;
            _measurements.Writer.TryWrite(finished);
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
        _samples.Writer.TryComplete(connectionLost);
        _measurements.Writer.TryComplete(connectionLost);
        EndConnection(connectionLost);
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

            if (characteristicId == Pm5Uuids.AdditionalStatus2)
            {
                _latestAdditionalStatus2 = Pm5AdditionalStatus2.Parse(payload);
                _measurementBuilder.Apply(_latestAdditionalStatus2);
                return;
            }

            ErgSample? sample = BuildSample(characteristicId, payload);
            if (sample is not null)
            {
                _samples.Writer.TryWrite(sample);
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

        _hasSegmentInProgress = false;
        _closesOnFinishedStatus = false;
        _measurements.Writer.TryWrite(_measurementBuilder.Complete(summary));
    }

    private ErgSample? BuildSample(Guid characteristicId, byte[] payload)
    {
        if (characteristicId == Pm5Uuids.GeneralStatus)
        {
            _latestGeneralStatus = Pm5GeneralStatus.Parse(payload);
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

        return null;
    }

    private void CloseSegmentFinishedWhileDisconnected()
    {
        if (!_closesOnFinishedStatus || !_hasSegmentInProgress || !HasFinished(_latestGeneralStatus!.WorkoutState) || MeasureSegmentSoFar() is not SegmentMeasurement finished)
        {
            return;
        }

        _closesOnFinishedStatus = false;
        _hasSegmentInProgress = false;
        _measurements.Writer.TryWrite(finished);
        LogSegmentFinishedWhileDisconnected(_logger, SerialNumber);
    }

    private SegmentMeasurement? MeasureSegmentSoFar()
    {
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reconnection attempt {Attempt} of {MaxAttempts} to PM5 {SerialNumber} failed.")]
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

    [LoggerMessage(Level = LogLevel.Information, Message = "Programming {Target} on PM5 {SerialNumber}.")]
    private static partial void LogProgrammingSegment(ILogger logger, string serialNumber, SegmentTarget target);

    [LoggerMessage(Level = LogLevel.Debug, Message = "→ PM5 {SerialNumber}: {Frame}")]
    private static partial void LogFrameSent(ILogger logger, string serialNumber, Pm5Bytes frame);

    [LoggerMessage(Level = LogLevel.Debug, Message = "← PM5 {SerialNumber} {Characteristic}: {Payload}")]
    private static partial void LogMessageReceived(ILogger logger, string serialNumber, Pm5CharacteristicName characteristic, Pm5Bytes payload);

    [LoggerMessage(Level = LogLevel.Error, Message = "Gave up reconnecting to PM5 {SerialNumber}.")]
    private static partial void LogReconnectionAbandoned(ILogger logger, string serialNumber);
}
