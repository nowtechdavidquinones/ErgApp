using System.Threading.Channels;

using ErgApp.Application.Ergs;
using ErgApp.Concept2.Bluetooth;
using ErgApp.Domain.Machines;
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
    private readonly Pm5RowingCharacteristics _characteristics;
    private readonly ILogger _logger;
    private readonly Pm5LiveSampleBuilder _sampleBuilder = new();
    private readonly Lock _sampleBuilderLock = new();
    private readonly Channel<ErgSample> _samples = Channel.CreateBounded<ErgSample>(
        new BoundedChannelOptions(BufferedSamples) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

    private int _isDisposed;

    internal Pm5ErgConnection(
        IAdapter adapter,
        IDevice device,
        string serialNumber,
        MachineType machine,
        Pm5RowingCharacteristics characteristics,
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

    public Task ProgramSegmentAsync(SegmentTarget target, CancellationToken cancellationToken)
    {
        throw new NotSupportedException("Programming segments on the PM5 needs the CSAFE commands, which are not implemented yet.");
    }

    public Task<SegmentMeasurement> WaitForSegmentMeasurementAsync(CancellationToken cancellationToken)
    {
        throw new NotSupportedException("Segment measurements from the PM5 need the CSAFE commands, which are not implemented yet.");
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _isDisposed, 1) == 1)
        {
            return;
        }

        _adapter.DeviceConnectionLost -= OnDeviceConnectionLost;
        foreach (ICharacteristic characteristic in _characteristics.All)
        {
            characteristic.ValueUpdated -= OnValueUpdated;
            await RunSafelyAsync(() => characteristic.StopUpdatesAsync(CancellationToken.None), "stop updates");
        }

        await RunSafelyAsync(() => _adapter.DisconnectDeviceAsync(_device, CancellationToken.None), "disconnect");
        _samples.Writer.TryComplete();
        ChangeState(ErgConnectionState.Disconnected);
    }

    internal async Task StartAsync(CancellationToken cancellationToken)
    {
        _adapter.DeviceConnectionLost += OnDeviceConnectionLost;
        foreach (ICharacteristic characteristic in _characteristics.All)
        {
            characteristic.ValueUpdated += OnValueUpdated;
            await characteristic.StartUpdatesAsync(cancellationToken);
        }
    }

    private void OnValueUpdated(object? sender, CharacteristicUpdatedEventArgs args)
    {
        try
        {
            ErgSample? sample = BuildSample(args.Characteristic);
            if (sample is not null)
            {
                _samples.Writer.TryWrite(sample);
            }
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
        _samples.Writer.TryComplete(new ErgConnectionLostException(Machine, SerialNumber));
    }

    private ErgSample? BuildSample(ICharacteristic characteristic)
    {
        byte[] payload = characteristic.Value ?? [];
        lock (_sampleBuilderLock)
        {
            if (characteristic.Id == Pm5Uuids.GeneralStatus)
            {
                return _sampleBuilder.Apply(Pm5GeneralStatus.Parse(payload));
            }

            if (characteristic.Id == Pm5Uuids.AdditionalStatus)
            {
                return _sampleBuilder.Apply(Pm5AdditionalStatus.Parse(payload));
            }

            if (characteristic.Id == Pm5Uuids.AdditionalStrokeData)
            {
                return _sampleBuilder.Apply(Pm5AdditionalStrokeData.Parse(payload));
            }

            return null;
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
