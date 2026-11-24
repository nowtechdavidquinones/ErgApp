using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;

using ErgApp.Application.Ergs;
using ErgApp.Concept2.Bluetooth;

using Plugin.BLE.Abstractions.Contracts;
using Plugin.BLE.Abstractions.EventArgs;

namespace ErgApp.Infrastructure.Bluetooth;

public sealed class Pm5ErgScanner(IAdapter adapter) : IErgScanner
{
    private const int ScanTimeoutMilliseconds = 15_000;

    public async IAsyncEnumerable<DiscoveredErg> ScanAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        Channel<DiscoveredErg> discoveredErgs = Channel.CreateUnbounded<DiscoveredErg>(new UnboundedChannelOptions { SingleReader = true });
        ConcurrentDictionary<Guid, byte> seenDevices = [];

        void OnDeviceDiscovered(object? sender, DeviceEventArgs args)
        {
            if (args.Device is not null
                && Pm5AdvertisedName.TryReadSerialNumber(AdvertisedDeviceName.Of(args.Device), out string? serialNumber)
                && seenDevices.TryAdd(args.Device.Id, 0))
            {
                discoveredErgs.Writer.TryWrite(new DiscoveredErg(args.Device.Id.ToString(), serialNumber));
            }
        }

        adapter.ScanMode = ScanMode.LowLatency;
        adapter.ScanTimeout = ScanTimeoutMilliseconds;
        adapter.DeviceDiscovered += OnDeviceDiscovered;
        try
        {
            Task scanning = ScanUntilFinishedAsync(discoveredErgs.Writer, cancellationToken);
            await foreach (DiscoveredErg erg in discoveredErgs.Reader.ReadAllAsync(cancellationToken))
            {
                yield return erg;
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

    private static bool IsPm5(IDevice device)
    {
        return Pm5AdvertisedName.TryReadSerialNumber(AdvertisedDeviceName.Of(device), out _);
    }

    private async Task ScanUntilFinishedAsync(ChannelWriter<DiscoveredErg> writer, CancellationToken cancellationToken)
    {
        try
        {
            await adapter.StartScanningForDevicesAsync(serviceUuids: null, IsPm5, allowDuplicatesKey: false, cancellationToken);
            writer.TryComplete();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            writer.TryComplete(exception);
        }
    }
}
