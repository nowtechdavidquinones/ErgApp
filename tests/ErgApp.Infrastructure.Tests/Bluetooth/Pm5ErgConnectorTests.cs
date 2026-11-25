using ErgApp.Application.Ergs;
using ErgApp.Concept2.Bluetooth;
using ErgApp.Concept2.Csafe;
using ErgApp.Domain.Machines;
using ErgApp.Infrastructure.Bluetooth;

using Microsoft.Extensions.Logging.Abstractions;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

using Plugin.BLE.Abstractions;
using Plugin.BLE.Abstractions.Contracts;
using Plugin.BLE.Abstractions.EventArgs;

namespace ErgApp.Infrastructure.Tests.Bluetooth;

public sealed class Pm5ErgConnectorTests
{
    private static readonly Guid s_deviceId = Guid.NewGuid();
    private static readonly DiscoveredErg s_erg = new(s_deviceId.ToString(), "430000001");

    private readonly IAdapter _adapter = Substitute.For<IAdapter>();
    private readonly IDevice _device = Substitute.For<IDevice>();
    private readonly IService _rowingService = Substitute.For<IService>();
    private readonly IService _controlService = Substitute.For<IService>();
    private readonly ICharacteristic _generalStatus = Substitute.For<ICharacteristic>();
    private readonly ICharacteristic _additionalStatus = Substitute.For<ICharacteristic>();
    private readonly ICharacteristic _strokeData = Substitute.For<ICharacteristic>();
    private readonly ICharacteristic _sampleRate = Substitute.For<ICharacteristic>();
    private readonly ICharacteristic _additionalStatus2 = Substitute.For<ICharacteristic>();
    private readonly ICharacteristic _summary = Substitute.For<ICharacteristic>();
    private readonly ICharacteristic _control = Substitute.For<ICharacteristic>();
    private readonly IService _deviceInformation = Substitute.For<IService>();
    private readonly ICharacteristic _firmware = Substitute.For<ICharacteristic>();
    private readonly ICharacteristic _machineType = Substitute.For<ICharacteristic>();

    public Pm5ErgConnectorTests()
    {
        _adapter.ConnectToKnownDeviceAsync(s_deviceId, Arg.Any<ConnectParameters>(), Arg.Any<CancellationToken>()).Returns(_device);
        _device.GetServiceAsync(Pm5Uuids.RowingService, Arg.Any<CancellationToken>()).Returns(_rowingService);
        _device.GetServiceAsync(Pm5Uuids.ControlService, Arg.Any<CancellationToken>()).Returns(_controlService);
        _rowingService.GetCharacteristicAsync(Pm5Uuids.AdditionalStatus2, Arg.Any<CancellationToken>()).Returns(_additionalStatus2);
        _rowingService.GetCharacteristicAsync(Pm5Uuids.EndOfWorkoutSummary, Arg.Any<CancellationToken>()).Returns(_summary);
        _controlService.GetCharacteristicAsync(Pm5Uuids.ControlReceive, Arg.Any<CancellationToken>()).Returns(_control);
        _rowingService.GetCharacteristicAsync(Pm5Uuids.GeneralStatus, Arg.Any<CancellationToken>()).Returns(_generalStatus);
        _rowingService.GetCharacteristicAsync(Pm5Uuids.AdditionalStatus, Arg.Any<CancellationToken>()).Returns(_additionalStatus);
        _rowingService.GetCharacteristicAsync(Pm5Uuids.AdditionalStrokeData, Arg.Any<CancellationToken>()).Returns(_strokeData);
        _rowingService.GetCharacteristicAsync(Pm5Uuids.SampleRate, Arg.Any<CancellationToken>()).Returns(_sampleRate);
        _controlService.GetCharacteristicAsync(Pm5Uuids.ControlTransmit, Arg.Any<CancellationToken>()).Returns((ICharacteristic?)null);
        _additionalStatus.CanRead.Returns(true);
        _device.GetServiceAsync(Pm5Uuids.DeviceInformationService, Arg.Any<CancellationToken>()).Returns(_deviceInformation);
        _deviceInformation.GetCharacteristicAsync(Pm5Uuids.FirmwareRevision, Arg.Any<CancellationToken>()).Returns(_firmware);
        _deviceInformation.GetCharacteristicAsync(Pm5Uuids.ErgMachineType, Arg.Any<CancellationToken>()).Returns(_machineType);
        MachineReportsType(Pm5ErgMachineType.StaticSki);
    }

    [Fact]
    public async Task ConnectAsync_ReturnsAConnectionForTheReportedMachine()
    {
        await using IErgConnection connection = await Connector().ConnectAsync(s_erg, null, CancellationToken.None);

        Assert.Equal(MachineType.SkiErg, connection.Machine);
        Assert.Equal("430000001", connection.SerialNumber);
        Assert.Equal(ErgConnectionState.Connected, connection.State);
    }

    [Fact]
    public async Task ConnectAsync_AsksForDataEveryQuarterSecondAndSubscribes()
    {
        await using IErgConnection connection = await Connector().ConnectAsync(s_erg, null, CancellationToken.None);

        await _sampleRate.Received(1).WriteAsync(
            Arg.Is<byte[]>(value => value.SequenceEqual(new[] { (byte)Pm5SampleRate.EveryQuarterSecond })),
            Arg.Any<CancellationToken>());
        await _generalStatus.Received(1).StartUpdatesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ConnectAsync_WithoutTheRowingService_DisconnectsAndThrows()
    {
        _device.GetServiceAsync(Pm5Uuids.RowingService, Arg.Any<CancellationToken>()).Returns((IService?)null);

        await Assert.ThrowsAsync<Pm5ProtocolException>(() => Connector().ConnectAsync(s_erg, null, CancellationToken.None));

        await _adapter.Received(1).DisconnectDeviceAsync(_device, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ConnectAsync_WithoutTheControlService_DisconnectsAndThrows()
    {
        _device.GetServiceAsync(Pm5Uuids.ControlService, Arg.Any<CancellationToken>()).Returns((IService?)null);

        await Assert.ThrowsAsync<Pm5ProtocolException>(() => Connector().ConnectAsync(s_erg, null, CancellationToken.None));

        await _adapter.Received(1).DisconnectDeviceAsync(_device, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ConnectAsync_WithAnUnknownMachine_DisconnectsAndThrows()
    {
        MachineReportsType((Pm5ErgMachineType)250);

        await Assert.ThrowsAsync<Pm5ProtocolException>(() => Connector().ConnectAsync(s_erg, null, CancellationToken.None));

        await _adapter.Received(1).DisconnectDeviceAsync(_device, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ConnectAsync_WhenThePm5AnswersTheMachineTypeCommand_UsesTheAnswerFirst()
    {
        ICharacteristic transmit = Substitute.For<ICharacteristic>();
        transmit.CanUpdate.Returns(true);
        _controlService.GetCharacteristicAsync(Pm5Uuids.ControlTransmit, Arg.Any<CancellationToken>()).Returns(transmit);
        _control.WriteAsync(Arg.Is<byte[]>(frame => frame.SequenceEqual(Pm5MachineTypeQuery.Request())), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                transmit.Value.Returns(CsafeFrame.Build([0x81, 0x7E, 0x03, 0xED, 0x01, (byte)Pm5ErgMachineType.Bike]));
                transmit.ValueUpdated += Raise.EventWith(transmit, new CharacteristicUpdatedEventArgs(transmit));
                return 0;
            });

        await using IErgConnection connection = await Connector().ConnectAsync(s_erg, MachineType.RowErg, CancellationToken.None);

        Assert.Equal(MachineType.BikeErg, connection.Machine);
        await _additionalStatus.DidNotReceive().ReadAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ConnectAsync_WhenTheTransmitCharacteristicHasNoNotifications_ConnectsWithoutListeningToIt()
    {
        ICharacteristic transmit = Substitute.For<ICharacteristic>();
        transmit.CanUpdate.Returns(false);
        _controlService.GetCharacteristicAsync(Pm5Uuids.ControlTransmit, Arg.Any<CancellationToken>()).Returns(transmit);

        await using IErgConnection connection = await Connector().ConnectAsync(s_erg, MachineType.RowErg, CancellationToken.None);

        await transmit.DidNotReceive().StartUpdatesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ConnectAsync_WithTheMachineTypeCharacteristic_UsesItBeforeAnythingElse()
    {
        _machineType.CanRead.Returns(true);
        _machineType.ReadAsync(Arg.Any<CancellationToken>()).Returns(([(byte)Pm5ErgMachineType.Bike], 0));

        await using IErgConnection connection = await Connector().ConnectAsync(s_erg, MachineType.RowErg, CancellationToken.None);

        Assert.Equal(MachineType.BikeErg, connection.Machine);
        await _additionalStatus.DidNotReceive().ReadAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ConnectAsync_WhenOnlyTheFirmwareCanBeRead_TellsTheMachineFromItsNumber()
    {
        _additionalStatus.CanRead.Returns(false);
        _firmware.CanRead.Returns(true);
        _firmware.ReadAsync(Arg.Any<CancellationToken>()).Returns(("336.067\0"u8.ToArray(), 0));

        await using IErgConnection connection = await Connector().ConnectAsync(s_erg, MachineType.RowErg, CancellationToken.None);

        Assert.Equal(MachineType.BikeErg, connection.Machine);
    }

    [Fact]
    public async Task ConnectAsync_WhenReadingTheDeviceInformationFails_StillConnects()
    {
        _device.GetServiceAsync(Pm5Uuids.DeviceInformationService, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("Not supported."));

        await using IErgConnection connection = await Connector().ConnectAsync(s_erg, MachineType.RowErg, CancellationToken.None);

        Assert.Equal(MachineType.SkiErg, connection.Machine);
    }

    [Fact]
    public async Task ConnectAsync_WhenThePm5StatusCannotBeRead_TakesTheMachineItWasChosenFor()
    {
        _additionalStatus.CanRead.Returns(false);

        await using IErgConnection connection = await Connector().ConnectAsync(s_erg, MachineType.BikeErg, CancellationToken.None);

        Assert.Equal(MachineType.BikeErg, connection.Machine);
        await _additionalStatus.DidNotReceive().ReadAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ConnectAsync_WhenThePm5StatusHasNoMachineType_TakesTheMachineItWasChosenFor()
    {
        _additionalStatus.ReadAsync(Arg.Any<CancellationToken>())
            .Returns((Pm5Payloads.AdditionalStatus(strokeRate: 0, heartRate: 255, machineType: 0)[..16], 0));

        await using IErgConnection connection = await Connector().ConnectAsync(s_erg, MachineType.RowErg, CancellationToken.None);

        Assert.Equal(MachineType.RowErg, connection.Machine);
    }

    [Fact]
    public async Task ConnectAsync_WhenThePm5SaysItsMachine_KeepsWhatThePm5SaysOverTheChoice()
    {
        await using IErgConnection connection = await Connector().ConnectAsync(s_erg, MachineType.RowErg, CancellationToken.None);

        Assert.Equal(MachineType.SkiErg, connection.Machine);
    }

    [Fact]
    public async Task ConnectAsync_WithoutMachineTypeAndWithoutAChoice_DisconnectsAndThrows()
    {
        _additionalStatus.CanRead.Returns(false);

        await Assert.ThrowsAsync<Pm5ProtocolException>(() => Connector().ConnectAsync(s_erg, null, CancellationToken.None));

        await _adapter.Received(1).DisconnectDeviceAsync(_device, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ConnectAsync_WhenSubscribingFails_DisconnectsAndThrows()
    {
        _strokeData.StartUpdatesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("Notify failed."));

        await Assert.ThrowsAsync<InvalidOperationException>(() => Connector().ConnectAsync(s_erg, null, CancellationToken.None));

        await _adapter.Received(1).DisconnectDeviceAsync(_device, Arg.Any<CancellationToken>());
        await _generalStatus.Received(1).StopUpdatesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ConnectAsync_WithAnInvalidDeviceId_ThrowsWithoutConnecting()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Connector().ConnectAsync(new DiscoveredErg("not-a-guid", "430000001"), null, CancellationToken.None));

        await _adapter.DidNotReceive().ConnectToKnownDeviceAsync(Arg.Any<Guid>(), Arg.Any<ConnectParameters>(), Arg.Any<CancellationToken>());
    }

    private Pm5ErgConnector Connector()
    {
        return new Pm5ErgConnector(_adapter, Pm5ReconnectionOptions.Default, TimeProvider.System, NullLoggerFactory.Instance);
    }

    private void MachineReportsType(Pm5ErgMachineType machineType)
    {
        _additionalStatus.ReadAsync(Arg.Any<CancellationToken>())
            .Returns((Pm5Payloads.AdditionalStatus(strokeRate: 0, heartRate: 255, machineType: (byte)machineType), 0));
    }
}
