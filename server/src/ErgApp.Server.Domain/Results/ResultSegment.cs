namespace ErgApp.Server.Domain.Results;

/// <summary>One segment of a workout as it was done. Anything the monitor did not report stays empty, never zero.</summary>
public sealed class ResultSegment
{
    public const int MaximumActivityLength = 60;
    public const int MaximumTechniqueLength = 512;

    private ResultSegment()
    {
    }

    public Guid ResultId { get; private set; }

    public int Position { get; private set; }

    /// <summary>Empty for an activity without a machine (burpees, a run outside).</summary>
    public ErgMachine? Machine { get; private set; }

    /// <summary>The name of an activity without a machine.</summary>
    public string? Activity { get; private set; }

    public SegmentTargetKind TargetKind { get; private set; }

    /// <summary>Meters, milliseconds or calories, as <see cref="TargetKind"/> says.</summary>
    public int TargetValue { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public TimeSpan Elapsed { get; private set; }

    public int Meters { get; private set; }

    public int Calories { get; private set; }

    public int AverageStrokeRate { get; private set; }

    public int AverageWatts { get; private set; }

    public int? AverageHeartRate { get; private set; }

    public int? StrokeCount { get; private set; }

    public int? DragFactor { get; private set; }

    public int? MaximumWatts { get; private set; }

    public int? MaximumHeartRate { get; private set; }

    /// <summary>The catalogue's code of an activity off the machines (burpee, snatch...), when it is one of them.</summary>
    public string? Movement { get; private set; }

    /// <summary>The load of an activity off the machines, in kilograms.</summary>
    public double? LoadKilograms { get; private set; }

    /// <summary>Repetitions done of an activity counted in repetitions (all of them, or as many as the time cap allowed).</summary>
    public int? Repetitions { get; private set; }

    /// <summary>The workout ended during this segment (time cap or stopped): only the last one can be.</summary>
    public bool IsPartial { get; private set; }

    /// <summary>
    /// How the strokes went on a machine (drive length, force, rhythm, the shape of the pull), in the line the app wrote
    /// once checked; none off the machines, from older apps, or when the line was not one. No score depends on it.
    /// </summary>
    public string? Technique { get; private set; }

    public DateTimeOffset FinishedAt => StartedAt + Elapsed;

    internal static ResultSegment From(Guid resultId, int position, SegmentInput input) => new()
    {
        ResultId = resultId,
        Position = position,
        Machine = input.Machine,
        Activity = input.Machine is null ? input.Activity!.Trim() : null,
        TargetKind = input.TargetKind,
        TargetValue = input.TargetKind == SegmentTargetKind.None ? 0 : input.TargetValue,
        StartedAt = input.StartedAt.ToUniversalTime(),
        Elapsed = input.Elapsed,
        Meters = input.Meters,
        Calories = input.Calories,
        AverageStrokeRate = input.AverageStrokeRate,
        AverageWatts = input.AverageWatts,
        AverageHeartRate = input.AverageHeartRate,
        StrokeCount = input.StrokeCount,
        DragFactor = input.DragFactor,
        MaximumWatts = input.MaximumWatts,
        MaximumHeartRate = input.MaximumHeartRate,
        IsPartial = input.IsPartial,
        Movement = input.Machine is null ? input.Movement : null,
        LoadKilograms = input.Machine is null ? input.LoadKilograms : null,
        Repetitions = input.Machine is null ? input.Repetitions : null,
        Technique = input.Machine is not null && input.Technique is { Length: > 0 and <= MaximumTechniqueLength } technique ? technique : null,
    };
}

/// <summary>A segment as the app sends it, before it is checked.</summary>
public sealed record SegmentInput(
    ErgMachine? Machine,
    string? Activity,
    SegmentTargetKind TargetKind,
    int TargetValue,
    DateTimeOffset StartedAt,
    TimeSpan Elapsed,
    int Meters,
    int Calories,
    int AverageStrokeRate,
    int AverageWatts,
    int? AverageHeartRate = null,
    int? StrokeCount = null,
    int? DragFactor = null,
    int? MaximumWatts = null,
    int? MaximumHeartRate = null,
    bool IsPartial = false,
    string? Movement = null,
    double? LoadKilograms = null,
    int? Repetitions = null,
    SegmentTrace? Trace = null,
    string? Technique = null);
