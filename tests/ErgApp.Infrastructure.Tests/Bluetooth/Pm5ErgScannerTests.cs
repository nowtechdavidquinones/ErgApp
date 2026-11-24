using System.Text;

using ErgApp.Application.Ergs;
using ErgApp.Concept2.Bluetooth;
using ErgApp.Infrastructure.Bluetooth;

using NSubstitute;

using Plugin.BLE.Abstractions;
using Plugin.BLE.Abstractions.Contracts;
using Plugin.BLE.Abstractions.EventArgs;

namespace ErgApp.Infrastructure.Tests.Bluetooth;

public sealed class Pm5ErgScannerTests
{
    private readonly IAdapter _adapter = Substitute.For<IAdapter>();

    [Fact]
    public async Task ScanAsync_ReturnsOnlyPm5Devices()
    {
        IDevice rower = Device("PM5 430000001");
        IDevice heartRateStrap = Device("HRM-Pro 12345");
        ScanWillFind(rower, heartRateStrap);

        List<DiscoveredErg> found = await ScanAllAsync();

        DiscoveredErg erg = Assert.Single(found);
        Assert.Equal(rower.Id.ToString(), erg.DeviceId);
        Assert.Equal("430000001", erg.SerialNumber);
    }

    [Fact]
    public async Task ScanAsync_ReturnsEachDeviceOnce()
    {
        IDevice rower = Device("PM5 430000001");
        ScanWillFind(rower, rower);

        List<DiscoveredErg> found = await ScanAllAsync();

        Assert.Single(found);
    }

    [Fact]
    public async Task ScanAsync_DoesNotFilterByServiceBecauseThePm5OnlyAdvertisesItsDiscoveryService()
    {
        ScanWillFind();

        await ScanAllAsync();

        await _adapter.Received(1).StartScanningForDevicesAsync(
            Arg.Is<Guid[]?>(services => services == null || services.Length == 0),
            Arg.Any<Func<IDevice, bool>>(),
            Arg.Any<bool>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ScanAsync_ListensContinuouslyInsteadOfSavingBattery()
    {
        ScanWillFind();

        await ScanAllAsync();

        _adapter.Received().ScanMode = ScanMode.LowLatency;
    }

    [Fact]
    public async Task ScanAsync_WhenTheNameOnlyComesInTheAdvertisement_StillFindsThePm5()
    {
        IDevice device = Device(null);
        device.AdvertisementRecords.Returns([new AdvertisementRecord(AdvertisementRecordType.CompleteLocalName, Encoding.UTF8.GetBytes("PM5 430000002 Row"))]);
        ScanWillFind(device);

        List<DiscoveredErg> found = await ScanAllAsync();

        Assert.Equal("430000002", Assert.Single(found).SerialNumber);
    }

    [Fact]
    public async Task ScanAsync_LetsThroughOnlyDevicesNamedLikeAPm5()
    {
        Func<IDevice, bool>? deviceFilter = null;
        _adapter.StartScanningForDevicesAsync(Arg.Any<Guid[]>(), Arg.Do<Func<IDevice, bool>>(filter => deviceFilter = filter), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        await ScanAllAsync();

        Assert.NotNull(deviceFilter);
        Assert.True(deviceFilter(Device("PM5 430000001 Row")));
        Assert.False(deviceFilter(Device("Galaxy Buds")));
    }

    [Fact]
    public async Task ScanAsync_WhenTheCallerStopsEarly_StopsScanningAndUnsubscribes()
    {
        TaskCompletionSource scanRunsUntilStopped = new();
        _adapter.IsScanning.Returns(true);
        _adapter.StartScanningForDevicesAsync(Arg.Any<Guid[]>(), Arg.Any<Func<IDevice, bool>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                RaiseDiscovered(Device("PM5 430000001"));
                return scanRunsUntilStopped.Task;
            });

        await foreach (DiscoveredErg _ in new Pm5ErgScanner(_adapter).ScanAsync(CancellationToken.None))
        {
            break;
        }

        await _adapter.Received(1).StopScanningForDevicesAsync();
        _adapter.Received(1).DeviceDiscovered -= Arg.Any<EventHandler<DeviceEventArgs>>();
    }

    [Fact]
    public async Task ScanAsync_WhenScanningFails_PropagatesTheError()
    {
        _adapter.StartScanningForDevicesAsync(Arg.Any<Guid[]>(), Arg.Any<Func<IDevice, bool>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("Bluetooth is off.")));

        await Assert.ThrowsAsync<InvalidOperationException>(ScanAllAsync);
    }

    private async Task<List<DiscoveredErg>> ScanAllAsync()
    {
        List<DiscoveredErg> found = [];
        await foreach (DiscoveredErg erg in new Pm5ErgScanner(_adapter).ScanAsync(CancellationToken.None))
        {
            found.Add(erg);
        }

        return found;
    }

    private void ScanWillFind(params IDevice[] devices)
    {
        _adapter.StartScanningForDevicesAsync(Arg.Any<Guid[]>(), Arg.Any<Func<IDevice, bool>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                foreach (IDevice device in devices)
                {
                    RaiseDiscovered(device);
                }

                return Task.CompletedTask;
            });
    }

    private void RaiseDiscovered(IDevice device)
    {
        _adapter.DeviceDiscovered += Raise.EventWith(_adapter, new DeviceEventArgs { Device = device });
    }

    private static IDevice Device(string? name)
    {
        IDevice device = Substitute.For<IDevice>();
        device.Id.Returns(Guid.NewGuid());
        device.Name.Returns(name);
        return device;
    }
}
