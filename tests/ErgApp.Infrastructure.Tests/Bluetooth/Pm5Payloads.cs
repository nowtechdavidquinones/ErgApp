namespace ErgApp.Infrastructure.Tests.Bluetooth;

internal static class Pm5Payloads
{
    public static byte[] GeneralStatus(int elapsedHundredths, int distanceTenths)
    {
        return
        [
            .. ThreeBytes(elapsedHundredths),
            .. ThreeBytes(distanceTenths),
            0x01, 0xFF, 0x01, 0x01, 0x02,
            0x00, 0x00, 0x00,
            0x00, 0x00, 0x00,
            0x80,
            0x78,
        ];
    }

    public static byte[] AdditionalStatus(byte strokeRate, byte heartRate, byte machineType)
    {
        return
        [
            0x00, 0x00, 0x00,
            0x00, 0x00,
            strokeRate,
            heartRate,
            0x00, 0x00,
            0x00, 0x00,
            0x00, 0x00,
            0x00, 0x00, 0x00,
            machineType,
        ];
    }

    public static byte[] AdditionalStrokeData(ushort strokePowerWatts)
    {
        return
        [
            0x00, 0x00, 0x00,
            (byte)strokePowerWatts, (byte)(strokePowerWatts >> 8),
            0x00, 0x00,
            0x01, 0x00,
            0x00, 0x00, 0x00,
            0x00, 0x00, 0x00,
        ];
    }

    private static byte[] ThreeBytes(int value)
    {
        return [(byte)value, (byte)(value >> 8), (byte)(value >> 16)];
    }
}
