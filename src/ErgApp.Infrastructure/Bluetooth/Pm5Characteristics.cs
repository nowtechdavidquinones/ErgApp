using Plugin.BLE.Abstractions.Contracts;

namespace ErgApp.Infrastructure.Bluetooth;

internal sealed record Pm5Characteristics(
    ICharacteristic GeneralStatus,
    ICharacteristic AdditionalStatus,
    ICharacteristic AdditionalStatus2,
    ICharacteristic AdditionalStrokeData,
    ICharacteristic EndOfWorkoutSummary,
    ICharacteristic ControlReceive)
{
    public IReadOnlyList<ICharacteristic> Notifying => [GeneralStatus, AdditionalStatus, AdditionalStatus2, AdditionalStrokeData, EndOfWorkoutSummary];
}
