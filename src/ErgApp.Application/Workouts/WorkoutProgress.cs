using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Workouts;

public sealed record WorkoutProgress(
    int CompletedSegments,
    int? TotalSegments,
    SegmentResult? LastResult,
    PlannedSegment? Next)
{
    public bool IsFinished => Next is null;
}
