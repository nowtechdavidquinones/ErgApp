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

    private readonly IAdapter _adapter;
    private readonly IDevice _device;
    private readonly Pm5Characteristics _characteristics;
    private readonly ILogger _logger;
    private readonly Pm5LiveSampleBuilder _sampleBuilder = new();
    private readonly Pm5SegmentMeasurementBuilder _measurementBuilder = new();
    private readonly Lock _messagesLock = new();
    private readonly Channel<ErgSample> _samples = Channel.CreateBounded<ErgSample>(
        new BoundedChannelOptions(BufferedSamples) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
    private readonly Channel<SegmentMeasurement> _measurements = Channel.CreateUnbounded<SegmentMeasurement>(
        new UnboundedChannelOptions { SingleReader = true });

    private Pm5GeneralStatus? _latestGeneralStatus;
    private Pm5AdditionalStatus? _latestAdditionalStatus;
    private Pm5AdditionalStatus2? _latestAdditionalStatus2;
    private int _isDisposed;

    internal Pm5ErgConnection(
        IAdapter adapter,
        IDevice device,
        string serialNumber,
        MachineType machine,
        Pm5Characteristics characteristics,
        ILogger logger)
    {
        _adapter = adapter;
        _device = device;
        _characteristics = characteristics;
        _logger = logger;
        SerialNumber = serialNumber;
        Machine = machine;
    }

    public string SerialNumber { get; }

    public MachineType Machine { get; }

    public ErgConnectionState State { get; private set; } = ErgConnectionState.Connected;

    public event EventHandler<ErgConnectionState>? StateChanged;

    public IAsyncEnumerable<ErgSample> ReadSamplesAsync(CancellationToken cancellationToken)
    {
        return _samples.Reader.ReadAllAsync(cancellationToken);
    }

    public async Task ProgramSegmentAsync(SegmentTarget target, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _isDisposed) == 1, this);
        byte[] frame = Pm5SegmentProgram.For(target);
        await _characteristics.ControlReceive.WriteAsync(frame, cancellationToken);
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
        SegmentMeasurement? partial = MeasureSegmentSoFar();
        await _characteristics.ControlReceive.WriteAsync(Pm5WorkoutProgram.Terminate(), cancellationToken);
        return partial;
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _isDisposed, 1) == 1)
        {
            return;
        }

        _adapter.DeviceConnectionLost -= OnDeviceConnectionLost;
        foreach (ICharacteristic characteristic in _characteristics.Notifying)
        {
            characteristic.ValueUpdated -= OnValueUpdated;
            await RunSafelyAsync(() => characteristic.StopUpdatesAsync(CancellationToken.None), "stop updates");
        }

        await RunSafelyAsync(() => _adapter.DisconnectDeviceAsync(_device, CancellationToken.None), "disconnect");
        _samples.Writer.TryComplete();
        _measurements.Writer.TryComplete();
        ChangeState(ErgConnectionState.Disconnected);
    }

    internal async Task StartAsync(CancellationToken cancellationToken)
    {
        _adapter.DeviceConnectionLost += OnDeviceConnectionLost;
        foreach (ICharacteristic characteristic in _characteristics.Notifying)
        {
            characteristic.ValueUpdated += OnValueUpdated;
            await characteristic.StartUpdatesAsync(cancellationToken);
        }
    }

    private void OnValueUpdated(object? sender, CharacteristicUpdatedEventArgs args)
    {
        try
        {
            HandleMessage(args.Characteristic.Id, args.Characteristic.Value ?? []);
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

        ChangeState(ErgConnectionState.Disconnected);
        ErgConnectionLostException connectionLost = new(Machine, SerialNumber);
        _samples.Writer.TryComplete(connectionLost);
        _measurements.Writer.TryComplete(connectionLost);
    }

    private void HandleMessage(Guid characteristicId, byte[] payload)
    {
        lock (_messagesLock)
        {
            if (characteristicId == Pm5Uuids.EndOfWorkoutSummary)
            {
                _measurements.Writer.TryWrite(_measurementBuilder.Complete(Pm5EndOfWorkoutSummary.Parse(payload)));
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

    private ErgSample? BuildSample(Guid characteristicId, byte[] payload)
    {
        if (characteristicId == Pm5Uuids.GeneralStatus)
        {
            _latestGeneralStatus = Pm5GeneralStatus.Parse(payload);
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

    private SegmentMeasurement? MeasureSegmentSoFar()
    {
        lock (_messagesLock)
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

    private void ChangeState(ErgConnectionState state)
    {
        State = state;
        StateChanged?.Invoke(this, state);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ignored a malformed message {CharacteristicId} from PM5 {SerialNumber}.")]
    private static partial void LogMalformedMessage(ILogger logger, Guid characteristicId, string serialNumber, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not {Step} while closing PM5 {SerialNumber}.")]
    private static partial void LogCloseStepFailed(ILogger logger, string step, string serialNumber, Exception exception);
}
