namespace ErgApp.Concept2.Bluetooth;

/// <summary>C2 rowing additional split/interval data (0x0038): the averages of the split or interval that just ended.</summary>
public sealed record Pm5AdditionalSplitIntervalData(
    TimeSpan ElapsedTime,
    int AverageStrokeRate,
    int? WorkHeartRate,
    int? RestHeartRate,
    TimeSpan AveragePace,
    int TotalCalories,
    int AverageCaloriesPerHour,
    double SpeedMetersPerSecond,
    int PowerWatts,
    int AverageDragFactor,
    int IntervalNumber,
    Pm5ErgMachineType? MachineType)
{
    private const int MessageLengthWithoutMachineType = 18;
    private const byte InvalidHeartRate = 255;

    public static Pm5AdditionalSplitIntervalData Parse(ReadOnlySpan<byte> payload)
    {
        Pm5PayloadReader reader = new(payload, MessageLengthWithoutMachineType, "Additional split/interval data");
        TimeSpan elapsedTime = Pm5Units.FromHundredthsOfSecond(reader.ReadUInt24());
        int averageStrokeRate = reader.ReadByte();
        byte workHeartRate = reader.ReadByte();
        byte restHeartRate = reader.ReadByte();
        TimeSpan averagePace = Pm5Units.FromTenthsOfSecond(reader.ReadUInt16());
        int totalCalories = reader.ReadUInt16();
        int averageCaloriesPerHour = reader.ReadUInt16();
        double speedMetersPerSecond = reader.ReadUInt16() / 1000.0;
        int powerWatts = reader.ReadUInt16();
        int averageDragFactor = reader.ReadByte();
        int intervalNumber = reader.ReadByte();
        Pm5ErgMachineType? machineType = payload.Length > MessageLengthWithoutMachineType ? (Pm5ErgMachineType)reader.ReadByte() : null;
        return new Pm5AdditionalSplitIntervalData(
            elapsedTime,
            averageStrokeRate,
            ValidHeartRate(workHeartRate),
            ValidHeartRate(restHeartRate),
            averagePace,
            totalCalories,
            averageCaloriesPerHour,
            speedMetersPerSecond,
            powerWatts,
            averageDragFactor,
            intervalNumber,
            machineType);
    }

    private static int? ValidHeartRate(byte heartRate) => heartRate is 0 or InvalidHeartRate ? null : heartRate;
}
