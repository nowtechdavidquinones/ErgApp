namespace ErgApp.Concept2.Bluetooth;

public sealed record Pm5AdditionalStatus2(
    TimeSpan ElapsedTime,
    int IntervalCount,
    int AveragePowerWatts,
    int TotalCalories,
    TimeSpan SplitAveragePace,
    int SplitAveragePowerWatts,
    TimeSpan LastSplitTime,
    int LastSplitDistanceMeters)
{
    private const int MessageLength = 20;

    public static Pm5AdditionalStatus2 Parse(ReadOnlySpan<byte> payload)
    {
        Pm5PayloadReader reader = new(payload, MessageLength, "Additional status 2");
        TimeSpan elapsedTime = Pm5Units.FromHundredthsOfSecond(reader.ReadUInt24());
        int intervalCount = reader.ReadByte();
        int averagePowerWatts = reader.ReadUInt16();
        int totalCalories = reader.ReadUInt16();
        TimeSpan splitAveragePace = Pm5Units.FromHundredthsOfSecond(reader.ReadUInt16());
        int splitAveragePowerWatts = reader.ReadUInt16();
        reader.Skip(2);
        TimeSpan lastSplitTime = Pm5Units.FromTenthsOfSecond(reader.ReadUInt24());
        int lastSplitDistanceMeters = reader.ReadUInt24();

        return new Pm5AdditionalStatus2(
            elapsedTime,
            intervalCount,
            averagePowerWatts,
            totalCalories,
            splitAveragePace,
            splitAveragePowerWatts,
            lastSplitTime,
            lastSplitDistanceMeters);
    }
}
