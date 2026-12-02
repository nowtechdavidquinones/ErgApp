namespace ErgApp.Server.Domain.Results;

/// <summary>
/// What looks wrong in a result read from a monitor without being impossible (the impossible is refused when it is
/// sent): the numbers of a segment that do not fit together the way a Concept2 monitor's do, or a pace no athlete has
/// held. A result with suspicions still counts; its box's coaches see it flagged and decide.
/// </summary>
public static class ResultIntegrity
{
    public const string WattsPace = "watts_pace";
    public const string RecordPace = "record_pace";
    public const string Strokes = "strokes";
    public const string StrokeLength = "stroke_length";
    public const string MaximumWatts = "max_watts";
    public const string HeartRate = "heart_rate";
    public const string NotSigned = "unsigned";
    public const string BadSignature = "bad_signature";

    /// <summary>The suspicions as they are kept: short codes, comma-separated, in order.</summary>
    public const int MaximumLength = 200;

    public static IReadOnlyList<string> SuspicionsOf(ResultInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.Origin != ResultOrigin.Monitor)
        {
            return [];
        }

        SortedSet<string> found = new(StringComparer.Ordinal);
        foreach (SegmentInput segment in input.Segments)
        {
            if (segment.Machine is ErgMachine machine)
            {
                found.UnionWith(SuspicionsOf(machine, segment));
            }
        }

        return [.. found];
    }

    private static IEnumerable<string> SuspicionsOf(ErgMachine machine, SegmentInput segment)
    {
        double seconds = segment.Elapsed.TotalSeconds;
        if (segment.Meters >= 100 && seconds > 0)
        {
            double secondsPerMeter = seconds / segment.Meters;

            // The monitor's power for a pace is 2.80 / pace³ (pace in seconds per meter). Its average over the strokes
            // is never much lower than the power of the average pace; much lower means meters without the work.
            if (machine != ErgMachine.Bike && segment.AverageWatts > 0 && segment.AverageWatts < 0.75 * (2.80 / Math.Pow(secondsPerMeter, 3)))
            {
                yield return WattsPace;
            }

            // Faster than the world records over that distance: 1:24 per 500 m rowing and 1:30 on the ski over 2,000 m
            // or more, 1:10 per 1,000 m on the bike over 4,000 m or more.
            bool record = machine switch
            {
                ErgMachine.Row => segment.Meters >= 2_000 && secondsPerMeter * 500 < 84,
                ErgMachine.Ski => segment.Meters >= 2_000 && secondsPerMeter * 500 < 90,
                _ => segment.Meters >= 4_000 && secondsPerMeter * 1_000 < 70,
            };
            if (record)
            {
                yield return RecordPace;
            }

            if (machine == ErgMachine.Row && segment.StrokeCount is >= 20 and int rowed && (double)segment.Meters / rowed > 22)
            {
                yield return StrokeLength;
            }
        }

        // The rate is strokes a minute while rowing; pauses only make the count smaller, never larger.
        if (segment.StrokeCount is int strokes && segment.AverageStrokeRate > 0 && seconds >= 60 && strokes > 1.4 * segment.AverageStrokeRate * seconds / 60)
        {
            yield return Strokes;
        }

        if (segment.MaximumWatts is int highest && segment.AverageWatts > 0 && highest < segment.AverageWatts)
        {
            yield return MaximumWatts;
        }

        if (segment.MaximumHeartRate is int top && segment.AverageHeartRate is int average && top < average)
        {
            yield return HeartRate;
        }
    }
}
