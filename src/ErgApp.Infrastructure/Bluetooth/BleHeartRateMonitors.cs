using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;

using ErgApp.Application.HeartRate;

using Plugin.BLE.Abstractions;
using Plugin.BLE.Abstractions.Contracts;
using Plugin.BLE.Abstractions.EventArgs;

namespace ErgApp.Infrastructure.Bluetooth;

/// <summary>
/// Heart rate straps and broadcasting watches over Bluetooth: found by the standard Heart Rate service and read from
/// its measurement characteristic, as ErgZone does with a Garmin set to broadcast its heart rate.
/// </summary>
public sealed class BleHeartRateMonitors(IAdapter adapter) : IHeartRateMonitors
{
    private const int ScanTimeoutMilliseconds = 15_000;

    public async IAsyncEnumerable<HeartRateDevice> ScanAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        Channel<HeartRateDevice> found = Channel.CreateUnbounded<HeartRateDevice>(new UnboundedChannelOptions { SingleReader = true });
        ConcurrentDictionary<Guid, byte> seen = [];

        void OnDeviceDiscovered(object? sender, DeviceEventArgs args)
        {
            if (args.Device is { } device && seen.TryAdd(device.Id, 0))
            {
                string? name = AdvertisedDeviceName.Of(device);
                found.Writer.TryWrite(new HeartRateDevice(device.Id.ToString(), string.IsNullOrWhiteSpace(name) ? device.Id.ToString()[..8] : name));
            }
        }

        adapter.ScanMode = ScanMode.LowLatency;
        adapter.ScanTimeout = ScanTimeoutMilliseconds;
        adapter.DeviceDiscovered += OnDeviceDiscovered;
        try
        {
            Task scanning = ScanAsync(found.Writer, cancellationToken);
            await foreach (HeartRateDevice device in found.Reader.ReadAllAsync(cancellationToken))
            {
                yield return device;
            }

            await scanning;
        }
        finally
        {
            adapter.DeviceDiscovered -= OnDeviceDiscovered;
            if (adapter.IsScanning)
            {
                await adapter.StopScanningForDevicesAsync();
            }
        }
    }

    public async Task<IHeartRateLink> ConnectAsync(string deviceId, IProgress<int> heartRates, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(heartRates);
        if (!Guid.TryParse(deviceId, out Guid id))
        {
            throw new ArgumentException($"'{deviceId}' is not a Bluetooth device id.", nameof(deviceId));
        }

        IDevice device = await adapter.ConnectToKnownDeviceAsync(id, default(ConnectParameters), cancellationToken);
        try
        {
            IService service = await device.GetServiceAsync(HeartRateMeasurement.Service, cancellationToken)
                ?? throw new InvalidOperationException("The device has no heart rate service.");
            ICharacteristic measurement = await service.GetCharacteristicAsync(HeartRateMeasurement.Characteristic, cancellationToken)
                ?? throw new InvalidOperationException("The device has no heart rate measurement.");
            Link link = new(adapter, device, measurement, heartRates);
            await link.StartAsync(cancellationToken);
            return link;
        }
        catch
        {
            await adapter.DisconnectDeviceAsync(device, CancellationToken.None);
            throw;
        }
    }

    private async Task ScanAsync(ChannelWriter<HeartRateDevice> writer, CancellationToken cancellationToken)
    {
        try
        {
            await adapter.StartScanningForDevicesAsync(serviceUuids: [HeartRateMeasurement.Service], deviceFilter: null, allowDuplicatesKey: false, cancellationToken);
            writer.TryComplete();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            writer.TryComplete(exception);
        }
    }

    /// <summary>The readings of one strap or watch, and word of when it drops (out of reach, switched off).</summary>
    private sealed class Link(IAdapter adapter, IDevice device, ICharacteristic measurement, IProgress<int> heartRates) : IHeartRateLink
    {
        private readonly TaskCompletionSource _lost = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Lost => _lost.Task;

        public async Task StartAsync(CancellationToken cancellationToken)
        {
            adapter.DeviceConnectionLost += OnConnectionLost;
            adapter.DeviceDisconnected += OnDisconnected;
            measurement.ValueUpdated += OnValueUpdated;
            await measurement.StartUpdatesAsync(cancellationToken);
        }

        public async ValueTask DisposeAsync()
        {
            adapter.DeviceConnectionLost -= OnConnectionLost;
            adapter.DeviceDisconnected -= OnDisconnected;
            measurement.ValueUpdated -= OnValueUpdated;
            try
            {
                // A device already gone cannot be told to stop; it is only let go.
                if (!_lost.Task.IsCompleted)
                {
                    await measurement.StopUpdatesAsync();
                }
            }
            finally
            {
                await adapter.DisconnectDeviceAsync(device, CancellationToken.None);
            }
        }

        private void OnConnectionLost(object? sender, DeviceErrorEventArgs args) => OnDisconnected(sender, args);

        private void OnDisconnected(object? sender, DeviceEventArgs args)
        {
            if (args.Device?.Id == device.Id)
            {
                _lost.TrySetResult();
            }
        }

        private void OnValueUpdated(object? sender, CharacteristicUpdatedEventArgs args)
        {
            if (HeartRateMeasurement.Parse(args.Characteristic.Value) is int beats)
            {
                heartRates.Report(beats);
            }
        }
    }
}
