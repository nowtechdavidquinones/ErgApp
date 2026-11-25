using ErgApp.Application.Ergs;
using ErgApp.Concept2.Bluetooth;
using ErgApp.Domain.Machines;

using Microsoft.Extensions.Logging;

using Plugin.BLE.Abstractions;
using Plugin.BLE.Abstractions.Contracts;

namespace ErgApp.Infrastructure.Bluetooth;

public sealed partial class Pm5ErgConnector(
    IAdapter adapter,
    Pm5ReconnectionOptions reconnectionOptions,
    TimeProvider timeProvider,
    ILoggerFactory loggerFactory) : IErgConnector
{
    private readonly ILogger _logger = loggerFactory.CreateLogger<Pm5ErgConnector>();

    public async Task<IErgConnection> ConnectAsync(DiscoveredErg erg, MachineType? expectedMachine, CancellationToken cancellationToken)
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
            connection = await PrepareConnectionAsync(device, erg.SerialNumber, expectedMachine, cancellationToken);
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

    private async Task<Pm5ErgConnection> PrepareConnectionAsync(IDevice device, string serialNumber, MachineType? expectedMachine, CancellationToken cancellationToken)
    {
        Pm5Characteristics characteristics = await Pm5DeviceSetup.PrepareAsync(device, serialNumber, cancellationToken);
        MachineType? reportedMachine = await TryReadMachineTypeAsync(characteristics.AdditionalStatus, serialNumber, cancellationToken);
        MachineType machine = reportedMachine
            ?? expectedMachine
            ?? throw new Pm5ProtocolException($"PM5 {serialNumber} does not say which machine it is.");
        if (reportedMachine is null)
        {
            LogMachineTrusted(_logger, serialNumber, machine);
        }

        Pm5Reconnection reconnection = new(token => ReconnectAsync(device, serialNumber, token), reconnectionOptions, timeProvider);

        return new Pm5ErgConnection(adapter, device, serialNumber, machine, characteristics, reconnection, loggerFactory.CreateLogger<Pm5ErgConnection>());
    }

    private async Task<Pm5Characteristics> ReconnectAsync(IDevice device, string serialNumber, CancellationToken cancellationToken)
    {
        await adapter.ConnectToDeviceAsync(device, default(ConnectParameters), cancellationToken);
        return await Pm5DeviceSetup.PrepareAsync(device, serialNumber, cancellationToken);
    }

    private async Task<MachineType?> TryReadMachineTypeAsync(ICharacteristic additionalStatus, string serialNumber, CancellationToken cancellationToken)
    {
        if (!additionalStatus.CanRead)
        {
            LogMachineTypeNotReadable(_logger, serialNumber);
            return null;
        }

        (byte[] payload, _) = await additionalStatus.ReadAsync(cancellationToken);
        Pm5ErgMachineType? machineType = Pm5AdditionalStatus.Parse(payload).MachineType;
        if (machineType is not Pm5ErgMachineType reported)
        {
            LogMachineTypeMissing(_logger, serialNumber, payload.Length);
            return null;
        }

        if (!reported.Family().TryToMachineType(out MachineType? machine))
        {
            LogMachineTypeUnknown(_logger, serialNumber, (byte)reported);
            return null;
        }

        return machine;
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

    [LoggerMessage(Level = LogLevel.Information, Message = "PM5 {SerialNumber} cannot be read directly, so it cannot say which machine it is.")]
    private static partial void LogMachineTypeNotReadable(ILogger logger, string serialNumber);

    [LoggerMessage(Level = LogLevel.Information, Message = "PM5 {SerialNumber} sent a {Length}-byte status without the machine type.")]
    private static partial void LogMachineTypeMissing(ILogger logger, string serialNumber, int length);

    [LoggerMessage(Level = LogLevel.Warning, Message = "PM5 {SerialNumber} reports an unknown machine type {MachineType}.")]
    private static partial void LogMachineTypeUnknown(ILogger logger, string serialNumber, byte machineType);

    [LoggerMessage(Level = LogLevel.Information, Message = "PM5 {SerialNumber} is taken as the {Machine} it was chosen for.")]
    private static partial void LogMachineTrusted(ILogger logger, string serialNumber, MachineType machine);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not disconnect PM5 {SerialNumber} after a failed connection.")]
    private static partial void LogDisconnectFailed(ILogger logger, string serialNumber, Exception exception);
}
