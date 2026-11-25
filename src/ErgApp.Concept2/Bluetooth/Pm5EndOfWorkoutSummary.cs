namespace ErgApp.Concept2.Bluetooth;

public sealed record Pm5EndOfWorkoutSummary(
    int LogEntry,
    TimeSpan ElapsedTime,
    double DistanceMeters,
    int AverageStrokeRate,
    int? EndingHeartRate,
    int? AverageHeartRate,
    int? MinimumHeartRate,
    int? MaximumHeartRate,
    byte AverageDragFactor,
    int? RecoveryHeartRate,
    TimeSpan AveragePace)
{
    private const int MessageLength = 20;

    public static Pm5EndOfWorkoutSummary Parse(ReadOnlySpan<byte> payload)
    {
        Pm5PayloadReader reader = new(payload, MessageLength, "End of workout summary");
        int logEntry = (int)((uint)reader.ReadUInt16() << 16 | reader.ReadUInt16());
        TimeSpan elapsedTime = Pm5Units.FromHundredthsOfSecond(reader.ReadUInt24());
        double distanceMeters = Pm5Units.MetersFromTenths(reader.ReadUInt24());
        int averageStrokeRate = reader.ReadByte();
        int? endingHeartRate = HeartRateOrNone(reader.ReadByte());
        int? averageHeartRate = HeartRateOrNone(reader.ReadByte());
        int? minimumHeartRate = HeartRateOrNone(reader.ReadByte());
        int? maximumHeartRate = HeartRateOrNone(reader.ReadByte());
        byte averageDragFactor = reader.ReadByte();
        int? recoveryHeartRate = HeartRateOrNone(reader.ReadByte());
        reader.Skip(1);
        TimeSpan averagePace = Pm5Units.FromTenthsOfSecond(reader.ReadUInt16());

        return new Pm5EndOfWorkoutSummary(
            logEntry,
            elapsedTime,
            distanceMeters,
            averageStrokeRate,
            endingHeartRate,
            averageHeartRate,
            minimumHeartRate,
            maximumHeartRate,
            averageDragFactor,
            recoveryHeartRate,
            averagePace);
    }

    private static int? HeartRateOrNone(byte heartRate)
    {
        return heartRate is 0 or byte.MaxValue ? null : heartRate;
    }
}
