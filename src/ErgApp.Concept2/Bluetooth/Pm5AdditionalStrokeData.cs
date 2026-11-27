namespace ErgApp.Concept2.Bluetooth;

public sealed record Pm5AdditionalStrokeData(
    TimeSpan ElapsedTime,
    int StrokePowerWatts,
    int StrokeCount,
    int CaloriesPerHour = 0,
    TimeSpan ProjectedWorkTime = default,
    int ProjectedWorkDistanceMeters = 0)
{
    private const int MinimumMessageLength = 15;

    public static Pm5AdditionalStrokeData Parse(ReadOnlySpan<byte> payload)
    {
        Pm5PayloadReader reader = new(payload, MinimumMessageLength, "Additional stroke data");
        TimeSpan elapsedTime = Pm5Units.FromHundredthsOfSecond(reader.ReadUInt24());
        int strokePowerWatts = reader.ReadUInt16();
        int caloriesPerHour = reader.ReadUInt16();
        int strokeCount = reader.ReadUInt16();
        TimeSpan projectedWorkTime = TimeSpan.FromSeconds(reader.ReadUInt24());
        int projectedWorkDistanceMeters = reader.ReadUInt24();

        return new Pm5AdditionalStrokeData(elapsedTime, strokePowerWatts, strokeCount, caloriesPerHour, projectedWorkTime, projectedWorkDistanceMeters);
    }
}
