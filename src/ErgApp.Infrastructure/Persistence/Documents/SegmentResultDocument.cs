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
    int? DragFactor = null);
