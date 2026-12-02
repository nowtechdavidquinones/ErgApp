namespace ErgApp.Infrastructure.Bluetooth;

/// <summary>
/// The Bluetooth Heart Rate Measurement characteristic (0x2A37): a flags byte whose lowest bit says whether the beats
/// per minute come in one byte or two (little-endian), then the value. The rest (energy, RR intervals) is not needed.
/// </summary>
public static class HeartRateMeasurement
{
    public static readonly Guid Service = Standard(0x180D);
    public static readonly Guid Characteristic = Standard(0x2A37);

    /// <summary>The beats per minute, or null when the payload is too short to hold them.</summary>
    public static int? Parse(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 2)
        {
            return null;
        }

        bool twoBytes = (payload[0] & 0x01) != 0;
        if (twoBytes)
        {
            return payload.Length < 3 ? null : payload[1] | (payload[2] << 8);
        }

        return payload[1];
    }

    private static Guid Standard(ushort shortId) => new($"0000{shortId:x4}-0000-1000-8000-00805f9b34fb");
}
