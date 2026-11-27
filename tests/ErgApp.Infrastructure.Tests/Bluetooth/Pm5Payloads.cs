namespace ErgApp.Infrastructure.Tests.Bluetooth;

internal static class Pm5Payloads
{
    public static byte[] GeneralStatus(int elapsedHundredths, int distanceTenths, byte workoutState = 0x01, byte workoutType = 0x01, byte rowingState = 0x01)
    {
        return
        [
            .. ThreeBytes(elapsedHundredths),
            .. ThreeBytes(distanceTenths),
            workoutType, 0xFF, workoutState, rowingState, 0x02,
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

    public static byte[] AdditionalStatus2(ushort averagePowerWatts, ushort totalCalories)
    {
        return
        [
            0x00, 0x00, 0x00,
            0x00,
            (byte)averagePowerWatts, (byte)(averagePowerWatts >> 8),
            (byte)totalCalories, (byte)(totalCalories >> 8),
            0x00, 0x00,
            0x00, 0x00,
            0x00, 0x00,
            0x00, 0x00, 0x00,
            0x00, 0x00, 0x00,
        ];
    }

    public static byte[] EndOfWorkoutSummary(int elapsedHundredths, int distanceTenths, byte averageStrokeRate)
    {
        return
        [
            0x00, 0x00, 0x00, 0x00,
            .. ThreeBytes(elapsedHundredths),
            .. ThreeBytes(distanceTenths),
            averageStrokeRate,
            0x00, 0x00, 0x00, 0x00,
            0x78,
            0x00,
            0x01,
            0x00, 0x00,
        ];
    }

    public static byte[] SplitIntervalData(int intervalTenths, int intervalMeters, byte intervalNumber, int elapsedHundredths = 0, int distanceTenths = 0)
    {
        return
        [
            .. ThreeBytes(elapsedHundredths),
            .. ThreeBytes(distanceTenths),
            .. ThreeBytes(intervalTenths),
            .. ThreeBytes(intervalMeters),
            0x00, 0x00,
            0x00, 0x00,
            0x01,
            intervalNumber,
        ];
    }

    public static byte[] AdditionalSplitIntervalData(byte averageStrokeRate, byte workHeartRate, ushort calories, ushort powerWatts, byte intervalNumber)
    {
        return
        [
            0x00, 0x00, 0x00,
            averageStrokeRate,
            workHeartRate,
            0x00,
            0x00, 0x00,
            (byte)calories, (byte)(calories >> 8),
            0x00, 0x00,
            0x00, 0x00,
            (byte)powerWatts, (byte)(powerWatts >> 8),
            0x78,
            intervalNumber,
            0x00,
        ];
    }

    private static byte[] ThreeBytes(int value)
    {
        return [(byte)value, (byte)(value >> 8), (byte)(value >> 16)];
    }
}
