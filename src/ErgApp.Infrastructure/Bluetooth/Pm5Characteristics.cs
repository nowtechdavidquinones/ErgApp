using Plugin.BLE.Abstractions.Contracts;

namespace ErgApp.Infrastructure.Bluetooth;

internal sealed record Pm5Characteristics(
    ICharacteristic GeneralStatus,
    ICharacteristic AdditionalStatus,
    ICharacteristic AdditionalStatus2,
    ICharacteristic AdditionalStrokeData,
    ICharacteristic EndOfWorkoutSummary,
    ICharacteristic ControlReceive,
    ICharacteristic? ControlTransmit = null)
{
    public IReadOnlyList<ICharacteristic> Notifying => ControlTransmit is null
        ? [GeneralStatus, AdditionalStatus, AdditionalStatus2, AdditionalStrokeData, EndOfWorkoutSummary]
        : [GeneralStatus, AdditionalStatus, AdditionalStatus2, AdditionalStrokeData, EndOfWorkoutSummary, ControlTransmit];
}
