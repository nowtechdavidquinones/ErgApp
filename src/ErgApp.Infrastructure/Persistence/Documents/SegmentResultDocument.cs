namespace ErgApp.Infrastructure.Persistence.Documents;

internal sealed record SegmentResultDocument(
    DateTimeOffset StartedAt,
    bool IsPartial,
    int Meters,
    TimeSpan ElapsedTime,
    int Calories,
    int AverageStrokeRate,
    int AverageWatts,
    int? AverageHeartRate = null,
    int? StrokeCount = null,
    int? MaximumWatts = null,
    int? MaximumHeartRate = null,
    int? DragFactor = null,
    IReadOnlyList<SplitDocument>? Splits = null,
    int? Repetitions = null,
    string? Trace = null,
    TimeSpan? TargetPace = null,
    TimeSpan? PaceMargin = null);

/// <summary>A split as stored; older workouts have none.</summary>
internal sealed record SplitDocument(
    int Number,
    int Meters,
    TimeSpan ElapsedTime,
    int? AverageStrokeRate = null,
    int? AverageWatts = null,
    int? Calories = null,
    int? HeartRate = null);
