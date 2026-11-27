using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Workouts;

public sealed record WorkoutProgress(
    int CompletedSegments,
    int? TotalSegments,
    SegmentResult? LastResult,
    PlannedSegment? Next,
    DateTimeOffset? RestEndsAt = null)
{
    /// <summary>Whether the athlete is resting after the last segment at that moment.</summary>
    public bool IsRestingAt(DateTimeOffset now) => RestEndsAt is DateTimeOffset restEndsAt && now < restEndsAt;

    public bool IsFinished => Next is null;
}
