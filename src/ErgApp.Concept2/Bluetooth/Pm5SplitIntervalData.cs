namespace ErgApp.Concept2.Bluetooth;

/// <summary>C2 rowing split/interval data (0x0037): sent by the PM5 when a split or an interval ends.</summary>
public sealed record Pm5SplitIntervalData(
    TimeSpan ElapsedTime,
    double DistanceMeters,
    TimeSpan IntervalTime,
    int IntervalDistanceMeters,
    TimeSpan IntervalRestTime,
    int IntervalRestDistanceMeters,
    byte IntervalType,
    int IntervalNumber)
{
    private const int MessageLength = 18;

    public static Pm5SplitIntervalData Parse(ReadOnlySpan<byte> payload)
    {
        Pm5PayloadReader reader = new(payload, MessageLength, "Split/interval data");
        TimeSpan elapsedTime = Pm5Units.FromHundredthsOfSecond(reader.ReadUInt24());
        double distanceMeters = Pm5Units.MetersFromTenths(reader.ReadUInt24());
        TimeSpan intervalTime = Pm5Units.FromTenthsOfSecond(reader.ReadUInt24());
        int intervalDistanceMeters = reader.ReadUInt24();
        TimeSpan intervalRestTime = TimeSpan.FromSeconds(reader.ReadUInt16());
        int intervalRestDistanceMeters = reader.ReadUInt16();
        byte intervalType = reader.ReadByte();
        int intervalNumber = reader.ReadByte();
        return new Pm5SplitIntervalData(
            elapsedTime,
            distanceMeters,
            intervalTime,
            intervalDistanceMeters,
            intervalRestTime,
            intervalRestDistanceMeters,
            intervalType,
            intervalNumber);
    }
}
