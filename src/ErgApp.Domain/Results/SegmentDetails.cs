namespace ErgApp.Domain.Results;

/// <summary>What the monitor adds about a segment beyond its totals; anything it did not report stays empty, never zero.</summary>
public sealed record SegmentDetails
{
    public static readonly SegmentDetails None = new();

    public SegmentDetails(int? strokeCount = null, int? maximumWatts = null, int? maximumHeartRate = null, int? dragFactor = null, StrokeTechnique? technique = null)
    {
        StrokeCount = strokeCount is > 0 ? strokeCount : null;
        MaximumWatts = maximumWatts is > 0 ? maximumWatts : null;
        MaximumHeartRate = maximumHeartRate is > 0 and < 255 ? maximumHeartRate : null;
        DragFactor = dragFactor is > 0 ? dragFactor : null;
        Technique = technique;
    }

    public int? StrokeCount { get; }

    public int? MaximumWatts { get; }

    public int? MaximumHeartRate { get; }

    public int? DragFactor { get; }

    /// <summary>How the strokes went on average (drive length, force, rhythm, the shape of the pull); none when the monitor did not say.</summary>
    public StrokeTechnique? Technique { get; }

    public bool IsEmpty => StrokeCount is null && MaximumWatts is null && MaximumHeartRate is null && DragFactor is null && Technique is null;
}
