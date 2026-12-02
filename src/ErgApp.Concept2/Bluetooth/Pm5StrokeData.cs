namespace ErgApp.Concept2.Bluetooth;

/// <summary>
/// The PM5's stroke data (0x0035), sent after each drive: how long the drive was, how hard it pulled on average and at
/// its peak (in tenths of a pound-force, as the PM5 counts it) and the work it did. The rest is in other messages.
/// </summary>
public sealed record Pm5StrokeData(
    TimeSpan ElapsedTime,
    double DriveLengthMeters,
    TimeSpan DriveTime,
    TimeSpan RecoveryTime,
    double PeakDriveForcePounds,
    double AverageDriveForcePounds,
    double WorkPerStrokeJoules,
    int StrokeCount)
{
    private const int MessageLength = 20;

    public static Pm5StrokeData Parse(ReadOnlySpan<byte> payload)
    {
        Pm5PayloadReader reader = new(payload, MessageLength, "Stroke data");
        TimeSpan elapsedTime = Pm5Units.FromHundredthsOfSecond(reader.ReadUInt24());
        reader.Skip(3);
        double driveLength = reader.ReadByte() / 100.0;
        TimeSpan driveTime = Pm5Units.FromHundredthsOfSecond(reader.ReadByte());
        TimeSpan recoveryTime = Pm5Units.FromHundredthsOfSecond(reader.ReadUInt16());
        reader.Skip(2);
        double peakForce = reader.ReadUInt16() / 10.0;
        double averageForce = reader.ReadUInt16() / 10.0;
        double work = reader.ReadUInt16() / 10.0;
        int strokeCount = reader.ReadUInt16();

        return new Pm5StrokeData(elapsedTime, driveLength, driveTime, recoveryTime, peakForce, averageForce, work, strokeCount);
    }
}
