using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Workouts;

public sealed record WorkoutProgress(
    int CompletedSegments,
    int TotalSegments,
    SegmentResult? LastResult,
    WorkoutSegment? NextSegment)
{
    public bool IsFinished => CompletedSegments == TotalSegments;
}
