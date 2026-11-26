namespace ErgApp.Concept2.Bluetooth;

public sealed record Pm5AdditionalStatus(
    TimeSpan ElapsedTime,
    double SpeedMetersPerSecond,
    int StrokeRate,
    int? HeartRate,
    TimeSpan CurrentPace,
    TimeSpan AveragePace,
    int RestDistanceMeters,
    TimeSpan RestTime,
    Pm5ErgMachineType? MachineType)
{
    private const int MessageLengthWithoutMachineType = 16;
    private const byte InvalidHeartRate = 255;

    public static Pm5AdditionalStatus Parse(ReadOnlySpan<byte> payload)
    {
        Pm5PayloadReader reader = new(payload, MessageLengthWithoutMachineType, "Additional status");
        TimeSpan elapsedTime = Pm5Units.FromHundredthsOfSecond(reader.ReadUInt24());
        double speedMetersPerSecond = reader.ReadUInt16() / 1000.0;
        int strokeRate = reader.ReadByte();
        byte heartRate = reader.ReadByte();
        TimeSpan currentPace = Pm5Units.FromHundredthsOfSecond(reader.ReadUInt16());
        TimeSpan averagePace = Pm5Units.FromHundredthsOfSecond(reader.ReadUInt16());
        int restDistanceMeters = reader.ReadUInt16();
        TimeSpan restTime = Pm5Units.FromHundredthsOfSecond(reader.ReadUInt24());
        Pm5ErgMachineType? machineType = payload.Length > MessageLengthWithoutMachineType ? (Pm5ErgMachineType)reader.ReadByte() : null;

        return new Pm5AdditionalStatus(
            elapsedTime,
            speedMetersPerSecond,
            strokeRate,
            heartRate is 0 or InvalidHeartRate ? null : heartRate,
            currentPace,
            averagePace,
            restDistanceMeters,
            restTime,
            machineType);
    }
}
