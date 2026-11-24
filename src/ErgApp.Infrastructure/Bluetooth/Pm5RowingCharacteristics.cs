using Plugin.BLE.Abstractions.Contracts;

namespace ErgApp.Infrastructure.Bluetooth;

internal sealed record Pm5RowingCharacteristics(
    ICharacteristic GeneralStatus,
    ICharacteristic AdditionalStatus,
    ICharacteristic AdditionalStrokeData)
{
    public IReadOnlyList<ICharacteristic> All => [GeneralStatus, AdditionalStatus, AdditionalStrokeData];
}
