using System.Text;

using ErgApp.Concept2.Bluetooth;
using ErgApp.Concept2.Csafe;
using ErgApp.Domain.Machines;

using Microsoft.Extensions.Logging;

using Plugin.BLE.Abstractions.Contracts;

namespace ErgApp.Infrastructure.Bluetooth;

/// <summary>
/// Finds out which machine a PM5 is attached to, trying every source a firmware may offer:
/// first the CSAFE command the specification gives for every firmware, then the machine type characteristic,
/// the machine type at the end of the additional status and the firmware number.
/// None of them is required, because each depends on the firmware version.
/// </summary>
internal sealed partial class Pm5MachineIdentifier(ILogger logger)
{
    private static readonly TimeSpan s_answerTimeout = TimeSpan.FromSeconds(2);

    public async Task<MachineType?> IdentifyAsync(IDevice device, Pm5Characteristics characteristics, string serialNumber, CancellationToken cancellationToken)
    {
        if (await AskMachineTypeAsync(characteristics, serialNumber, cancellationToken) is MachineType fromCommand)
        {
            LogIdentified(logger, serialNumber, fromCommand, "answer to the machine type command");
            await LogFirmwareAsync(device, serialNumber, cancellationToken);
            return fromCommand;
        }

        IService? deviceInformation = await TryAsync(() => device.GetServiceAsync(Pm5Uuids.DeviceInformationService, cancellationToken), serialNumber, "device information");
        string? firmware = await ReadFirmwareAsync(deviceInformation, serialNumber, cancellationToken);
        if (firmware is not null)
        {
            LogFirmware(logger, serialNumber, firmware);
        }

        if (await ReadMachineTypeCharacteristicAsync(deviceInformation, serialNumber, cancellationToken) is MachineType fromCharacteristic)
        {
            LogIdentified(logger, serialNumber, fromCharacteristic, "machine type characteristic");
            return fromCharacteristic;
        }

        if (await ReadMachineTypeFromStatusAsync(characteristics.AdditionalStatus, serialNumber, cancellationToken) is MachineType fromStatus)
        {
            LogIdentified(logger, serialNumber, fromStatus, "additional status");
            return fromStatus;
        }

        if (Pm5Firmware.Family(firmware).TryToMachineType(out MachineType? fromFirmware))
        {
            LogIdentified(logger, serialNumber, fromFirmware.Value, "firmware number");
            return fromFirmware;
        }

        LogNotIdentified(logger, serialNumber);
        return null;
    }

    private async Task<MachineType?> AskMachineTypeAsync(Pm5Characteristics characteristics, string serialNumber, CancellationToken cancellationToken)
    {
        if (characteristics.ControlTransmit is not ICharacteristic transmit)
        {
            return null;
        }

        byte[]? answer = await TryAsync(
            () => Pm5CommandExchange.AskAsync(characteristics.ControlReceive, transmit, Pm5MachineTypeQuery.Request(), s_answerTimeout, cancellationToken),
            serialNumber,
            "machine type command");
        if (answer is null)
        {
            LogNoAnswer(logger, serialNumber);
            return null;
        }

        return Pm5MachineTypeQuery.TryReadAnswer(answer, out byte machineType) ? ToMachine((Pm5ErgMachineType)machineType, serialNumber) : null;
    }

    private async Task LogFirmwareAsync(IDevice device, string serialNumber, CancellationToken cancellationToken)
    {
        IService? deviceInformation = await TryAsync(() => device.GetServiceAsync(Pm5Uuids.DeviceInformationService, cancellationToken), serialNumber, "device information");
        if (await ReadFirmwareAsync(deviceInformation, serialNumber, cancellationToken) is string firmware)
        {
            LogFirmware(logger, serialNumber, firmware);
        }
    }

    private async Task<string?> ReadFirmwareAsync(IService? deviceInformation, string serialNumber, CancellationToken cancellationToken)
    {
        byte[]? value = await ReadOptionalAsync(deviceInformation, Pm5Uuids.FirmwareRevision, serialNumber, cancellationToken);
        return value is { Length: > 0 } ? Encoding.ASCII.GetString(value).TrimEnd('\0', ' ') : null;
    }

    private async Task<MachineType?> ReadMachineTypeCharacteristicAsync(IService? deviceInformation, string serialNumber, CancellationToken cancellationToken)
    {
        byte[]? value = await ReadOptionalAsync(deviceInformation, Pm5Uuids.ErgMachineType, serialNumber, cancellationToken);
        return value is { Length: > 0 } ? ToMachine((Pm5ErgMachineType)value[0], serialNumber) : null;
    }

    private async Task<MachineType?> ReadMachineTypeFromStatusAsync(ICharacteristic additionalStatus, string serialNumber, CancellationToken cancellationToken)
    {
        if (!additionalStatus.CanRead)
        {
            return null;
        }

        (byte[] payload, _) = await TryAsync(() => additionalStatus.ReadAsync(cancellationToken), serialNumber, "additional status");
        if (payload is null)
        {
            return null;
        }

        try
        {
            return Pm5AdditionalStatus.Parse(payload).MachineType is Pm5ErgMachineType reported ? ToMachine(reported, serialNumber) : null;
        }
        catch (Pm5ProtocolException exception)
        {
            LogSourceFailed(logger, serialNumber, "additional status", exception);
            return null;
        }
    }

    private async Task<byte[]?> ReadOptionalAsync(IService? service, Guid characteristicId, string serialNumber, CancellationToken cancellationToken)
    {
        if (service is null)
        {
            return null;
        }

        string source = Pm5Uuids.ShortName(characteristicId);
        ICharacteristic? characteristic = await TryAsync(() => service.GetCharacteristicAsync(characteristicId, cancellationToken), serialNumber, source);
        if (characteristic is not { CanRead: true })
        {
            return null;
        }

        (byte[] value, _) = await TryAsync(() => characteristic.ReadAsync(cancellationToken), serialNumber, source);
        return value;
    }

    private MachineType? ToMachine(Pm5ErgMachineType reported, string serialNumber)
    {
        if (reported.Family().TryToMachineType(out MachineType? machine))
        {
            return machine;
        }

        LogUnknownMachineType(logger, serialNumber, (byte)reported);
        return null;
    }

    private async Task<T> TryAsync<T>(Func<Task<T>> read, string serialNumber, string source)
    {
        try
        {
            return await read();
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            LogSourceFailed(logger, serialNumber, source, exception);
            return default!;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "PM5 {SerialNumber} did not answer the machine type command; trying the other ways.")]
    private static partial void LogNoAnswer(ILogger logger, string serialNumber);

    [LoggerMessage(Level = LogLevel.Information, Message = "PM5 {SerialNumber} runs firmware {Firmware}.")]
    private static partial void LogFirmware(ILogger logger, string serialNumber, string firmware);

    [LoggerMessage(Level = LogLevel.Information, Message = "PM5 {SerialNumber} is a {Machine}, from its {Source}.")]
    private static partial void LogIdentified(ILogger logger, string serialNumber, MachineType machine, string source);

    [LoggerMessage(Level = LogLevel.Information, Message = "PM5 {SerialNumber} does not say which machine it is.")]
    private static partial void LogNotIdentified(ILogger logger, string serialNumber);

    [LoggerMessage(Level = LogLevel.Warning, Message = "PM5 {SerialNumber} reports an unknown machine type {MachineType}.")]
    private static partial void LogUnknownMachineType(ILogger logger, string serialNumber, byte machineType);

    [LoggerMessage(Level = LogLevel.Debug, Message = "PM5 {SerialNumber}: could not use its {Source}.")]
    private static partial void LogSourceFailed(ILogger logger, string serialNumber, string source, Exception exception);
}
