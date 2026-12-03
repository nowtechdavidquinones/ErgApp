using ErgApp.Concept2.Bluetooth;

using Plugin.BLE.Abstractions.Contracts;

namespace ErgApp.Infrastructure.Bluetooth;

internal static class Pm5DeviceSetup
{
    public static async Task<Pm5Characteristics> PrepareAsync(IDevice device, string serialNumber, CancellationToken cancellationToken)
    {
        IService rowingService = await RequiredServiceAsync(device, Pm5Uuids.RowingService, serialNumber, cancellationToken);
        IService controlService = await RequiredServiceAsync(device, Pm5Uuids.ControlService, serialNumber, cancellationToken);

        Pm5Characteristics characteristics = new(
            await RequiredCharacteristicAsync(rowingService, Pm5Uuids.GeneralStatus, serialNumber, cancellationToken),
            await RequiredCharacteristicAsync(rowingService, Pm5Uuids.AdditionalStatus, serialNumber, cancellationToken),
            await RequiredCharacteristicAsync(rowingService, Pm5Uuids.AdditionalStatus2, serialNumber, cancellationToken),
            await RequiredCharacteristicAsync(rowingService, Pm5Uuids.AdditionalStrokeData, serialNumber, cancellationToken),
            await RequiredCharacteristicAsync(rowingService, Pm5Uuids.EndOfWorkoutSummary, serialNumber, cancellationToken),
            await RequiredCharacteristicAsync(controlService, Pm5Uuids.ControlReceive, serialNumber, cancellationToken),
            await NotifyingOrNoneAsync(controlService, Pm5Uuids.ControlTransmit, cancellationToken),
            await NotifyingOrNoneAsync(rowingService, Pm5Uuids.SplitIntervalData, cancellationToken),
            await NotifyingOrNoneAsync(rowingService, Pm5Uuids.AdditionalSplitIntervalData, cancellationToken),
            await NotifyingOrNoneAsync(rowingService, Pm5Uuids.StrokeData, cancellationToken),
            await NotifyingOrNoneAsync(rowingService, Pm5Uuids.ForceCurveData, cancellationToken));
        ICharacteristic sampleRate = await RequiredCharacteristicAsync(rowingService, Pm5Uuids.SampleRate, serialNumber, cancellationToken);

        await sampleRate.WriteAsync([(byte)Pm5SampleRate.EveryQuarterSecond], cancellationToken);
        return characteristics;
    }

    /// <summary>
    /// Optional characteristics are only listened to when the PM5 offers notifications on them: the specification lists the
    /// transmit one as READ, without the split/interval data the PM5 is programmed one segment at a time, and without the
    /// stroke data or the force curve there is just no drive length, force or shape of the pull.
    /// </summary>
    private static async Task<ICharacteristic?> NotifyingOrNoneAsync(IService service, Guid id, CancellationToken cancellationToken)
    {
        ICharacteristic? characteristic = await service.GetCharacteristicAsync(id, cancellationToken);
        return characteristic is { CanUpdate: true } ? characteristic : null;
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
}
