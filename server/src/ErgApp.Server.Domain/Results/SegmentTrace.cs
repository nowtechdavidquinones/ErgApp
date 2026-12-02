namespace ErgApp.Server.Domain.Results;

/// <summary>A moment of a segment on a machine as the phone recorded it from the monitor.</summary>
/// <param name="Tenths">Tenths of a second since the segment started.</param>
/// <param name="HeartRate">Beats a minute; 0 without a strap.</param>
public sealed record TraceSample(int Tenths, int Meters, int Watts, int StrokeRate, int HeartRate);

/// <summary>A segment's trace as it arrived: the packed text that is kept, and its moments when it could be read.</summary>
/// <param name="Samples">Null when the text is not a trace: kept out, and the result is flagged.</param>
public sealed record SegmentTrace(string Encoded, IReadOnlyList<TraceSample>? Samples);

/// <summary>A segment's trace kept with its result, apart from it so rankings never load it.</summary>
public sealed class ResultTrace
{
    public const int MaximumLength = 120_000;

    private ResultTrace()
    {
        Data = string.Empty;
    }

    public Guid ResultId { get; private set; }

    public int Position { get; private set; }

    /// <summary>The packed trace, as the app sent it.</summary>
    public string Data { get; private set; }

    internal static ResultTrace Of(Guid resultId, int position, string data) => new() { ResultId = resultId, Position = position, Data = data };
}
