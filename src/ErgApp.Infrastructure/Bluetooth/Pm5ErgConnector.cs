using ErgApp.Application.Ergs;
using ErgApp.Concept2.Bluetooth;
using ErgApp.Domain.Machines;

using Microsoft.Extensions.Logging;

using Plugin.BLE.Abstractions;
using Plugin.BLE.Abstractions.Contracts;

namespace ErgApp.Infrastructure.Bluetooth;

public sealed partial class Pm5ErgConnector(IAdapter adapter, ILoggerFactory loggerFactory) : IErgConnector
{
    private readonly ILogger _logger = loggerFactory.CreateLogger<Pm5ErgConnector>();

    public async Task<IErgConnection> ConnectAsync(DiscoveredErg erg, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(erg);
        if (!Guid.TryParse(erg.DeviceId, out Guid deviceId))
        {
            throw new ArgumentException($"'{erg.DeviceId}' is not a Bluetooth device id.", nameof(erg));
        }

        IDevice device = await adapter.ConnectToKnownDeviceAsync(deviceId, default(ConnectParameters), cancellationToken);
        Pm5ErgConnection connection;
        try
        {
            connection = await PrepareConnectionAsync(device, erg.SerialNumber, cancellationToken);
        }
        catch
        {
            await DisconnectSafelyAsync(device, erg.SerialNumber);
            throw;
        }

        try
        {
            await connection.StartAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private async Task<Pm5ErgConnection> PrepareConnectionAsync(IDevice device, string serialNumber, CancellationToken cancellationToken)
    {
        IService rowingService = await RequiredServiceAsync(device, Pm5Uuids.RowingService, serialNumber, cancellationToken);
        IService controlService = await RequiredServiceAsync(device, Pm5Uuids.ControlService, serialNumber, cancellationToken);

        Pm5Characteristics characteristics = new(
            await RequiredCharacteristicAsync(rowingService, Pm5Uuids.GeneralStatus, serialNumber, cancellationToken),
            await RequiredCharacteristicAsync(rowingService, Pm5Uuids.AdditionalStatus, serialNumber, cancellationToken),
            await RequiredCharacteristicAsync(rowingService, Pm5Uuids.AdditionalStatus2, serialNumber, cancellationToken),
            await RequiredCharacteristicAsync(rowingService, Pm5Uuids.AdditionalStrokeData, serialNumber, cancellationToken),
            await RequiredCharacteristicAsync(rowingService, Pm5Uuids.EndOfWorkoutSummary, serialNumber, cancellationToken),
            await RequiredCharacteristicAsync(controlService, Pm5Uuids.ControlReceive, serialNumber, cancellationToken));
        ICharacteristic sampleRate = await RequiredCharacteristicAsync(rowingService, Pm5Uuids.SampleRate, serialNumber, cancellationToken);

        await sampleRate.WriteAsync([(byte)Pm5SampleRate.EveryQuarterSecond], cancellationToken);
        MachineType machine = await ReadMachineTypeAsync(characteristics.AdditionalStatus, serialNumber, cancellationToken);

        return new Pm5ErgConnection(adapter, device, serialNumber, machine, characteristics, loggerFactory.CreateLogger<Pm5ErgConnection>());
    }

    private static async Task<IService> RequiredServiceAsync(IDevice device, Guid id, string serialNumber, CancellationToken cancellationToken)
    {
        return await device.GetServiceAsync(id, cancellationToken)
            ?? throw new Pm5ProtocolException($"PM5 {serialNumber} does not offer the service {id}.");
    }

    private static async Task<ICharacteristic> RequiredCharacteristicAsync(IService service, Guid id, string serialNumber, CancellationToken cancellationToken)
    {
        return await service.GetCharacteristicAsync(id, cancellationToken)
            ?? throw new Pm5ProtocolException($"PM5 {serialNumber} does not offer the characteristic {id}.");
    }

    private static async Task<MachineType> ReadMachineTypeAsync(ICharacteristic additionalStatus, string serialNumber, CancellationToken cancellationToken)
    {
        (byte[] payload, _) = await additionalStatus.ReadAsync(cancellationToken);
        Pm5ErgMachineType machineType = Pm5AdditionalStatus.Parse(payload).MachineType;
        return machineType.Family().TryToMachineType(out MachineType? machine)
            ? machine.Value
            : throw new Pm5ProtocolException($"PM5 {serialNumber} reports an unknown machine type ({(byte)machineType}).");
    }

    private async Task DisconnectSafelyAsync(IDevice device, string serialNumber)
    {
        try
        {
            await adapter.DisconnectDeviceAsync(device, CancellationToken.None);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogDisconnectFailed(_logger, serialNumber, exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not disconnect PM5 {SerialNumber} after a failed connection.")]
    private static partial void LogDisconnectFailed(ILogger logger, string serialNumber, Exception exception);
}
