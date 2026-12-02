namespace ErgApp.Server.Domain.Results;

/// <summary>
/// What looks wrong in a result read from a monitor without being impossible (the impossible is refused when it is
/// sent): the numbers of a segment that do not fit together the way a Concept2 monitor's do, or a pace no athlete has
/// held. A result with suspicions still counts; its box's coaches see it flagged and decide.
/// </summary>
public static class ResultIntegrity
{
    /// <summary>Too short to judge: under a minute or a few moments, the trace is only kept.</summary>
    private const int FewestSamplesToJudge = 20;
    public const string WattsPace = "watts_pace";
    public const string RecordPace = "record_pace";
    public const string Strokes = "strokes";
    public const string StrokeLength = "stroke_length";
    public const string MaximumWatts = "max_watts";
    public const string HeartRate = "heart_rate";
    public const string NotSigned = "unsigned";
    public const string BadSignature = "bad_signature";

    /// <summary>What the monitor said second by second does not add up to the segment's totals, or cannot be read.</summary>
    public const string Trace = "trace";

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

        if (segment.Trace is SegmentTrace trace && !TraceAddsUp(segment, trace))
        {
            yield return Trace;
        }
    }

    /// <summary>
    /// The trace, added up again, tells the same as the segment: no moment after it ended, the meters it reached when
    /// it starts from zero (the monitor counts a whole program on and on otherwise), and the same average power within
    /// a wide margin (pauses leave zeros, so they are left out). Generous on purpose: only a made-up segment is far off.
    /// </summary>
    private static bool TraceAddsUp(SegmentInput segment, SegmentTrace trace)
    {
        if (trace.Samples is not { } samples)
        {
            return false;
        }

        if (samples.Count < FewestSamplesToJudge || segment.Elapsed < TimeSpan.FromMinutes(1))
        {
            return true;
        }

        if (samples[^1].Tenths > (segment.Elapsed.TotalSeconds + 5) * 10)
        {
            return false;
        }

        bool fromZero = samples[0].Meters <= 50 && samples.Zip(samples.Skip(1)).All(pair => pair.Second.Meters >= pair.First.Meters);
        if (fromZero && segment.Meters > 0 && Math.Abs(samples[^1].Meters - segment.Meters) > Math.Max(30, segment.Meters * 0.05))
        {
            return false;
        }

        List<int> working = [.. samples.Where(sample => sample.Watts > 0).Select(sample => sample.Watts)];
        return segment.AverageWatts <= 0 || working.Count < FewestSamplesToJudge
            || Math.Abs(working.Average() - segment.AverageWatts) <= segment.AverageWatts * 0.3;
    }
}
