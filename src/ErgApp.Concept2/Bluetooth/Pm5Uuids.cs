using System.Globalization;

namespace ErgApp.Concept2.Bluetooth;

public static class Pm5Uuids
{
    public static readonly Guid DeviceInformationService = For(0x0010);
    public static readonly Guid FirmwareRevision = For(0x0014);
    public static readonly Guid ErgMachineType = For(0x0016);
    public static readonly Guid ControlService = For(0x0020);
    public static readonly Guid ControlReceive = For(0x0021);
    public static readonly Guid ControlTransmit = For(0x0022);
    public static readonly Guid RowingService = For(0x0030);
    public static readonly Guid GeneralStatus = For(0x0031);
    public static readonly Guid AdditionalStatus = For(0x0032);
    public static readonly Guid AdditionalStatus2 = For(0x0033);
    public static readonly Guid SampleRate = For(0x0034);
    public static readonly Guid StrokeData = For(0x0035);
    public static readonly Guid AdditionalStrokeData = For(0x0036);
    public static readonly Guid SplitIntervalData = For(0x0037);
    public static readonly Guid AdditionalSplitIntervalData = For(0x0038);
    public static readonly Guid EndOfWorkoutSummary = For(0x0039);
    public static readonly Guid ForceCurveData = For(0x003D);

    public static string ShortName(Guid id) => id.ToString("D", CultureInfo.InvariantCulture)[4..8].ToUpperInvariant();

    public static Guid For(ushort shortId)
    {
        return Guid.Parse(string.Create(CultureInfo.InvariantCulture, $"CE06{shortId:X4}-43E5-11E4-916C-0800200C9A66"));
    }
}
