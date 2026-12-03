using Plugin.BLE.Abstractions.Contracts;

namespace ErgApp.Infrastructure.Bluetooth;

internal sealed record Pm5Characteristics(
    ICharacteristic GeneralStatus,
    ICharacteristic AdditionalStatus,
    ICharacteristic AdditionalStatus2,
    ICharacteristic AdditionalStrokeData,
    ICharacteristic EndOfWorkoutSummary,
    ICharacteristic ControlReceive,
    ICharacteristic? ControlTransmit = null,
    ICharacteristic? SplitIntervalData = null,
    ICharacteristic? AdditionalSplitIntervalData = null,
    ICharacteristic? StrokeData = null,
    ICharacteristic? ForceCurveData = null)
{
    /// <summary>Intervals are closed one by one from the split/interval data, so both messages must be there.</summary>
    public bool CanFollowIntervals => SplitIntervalData is not null && AdditionalSplitIntervalData is not null;

    public IReadOnlyList<ICharacteristic> Notifying =>
        [.. new[] { GeneralStatus, AdditionalStatus, AdditionalStatus2, AdditionalStrokeData, EndOfWorkoutSummary, SplitIntervalData, AdditionalSplitIntervalData, ControlTransmit, StrokeData, ForceCurveData }.OfType<ICharacteristic>()];
}
