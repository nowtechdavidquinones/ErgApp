namespace ErgApp.Contracts.V1.Results;

/// <summary>
/// A workout the app recorded. <see cref="Id"/> is made by the app when the workout ends, so sending it again (a retry
/// after losing the connection) never creates a second copy. Times are in milliseconds; the server works out the
/// totals and the score itself. A result for the box's WOD (<see cref="WodId"/>) must be shared with that box, follow
/// its plan and be done on its day or the six days after. <see cref="Scaled"/> says it was done scaled, not as
/// prescribed (Rx): rankings put Rx first and can show one division only. <see cref="Hidden"/> keeps it out of every
/// ranking from the start.
/// </summary>
public sealed record UploadResultRequest(
    Guid Id,
    Guid? BoxId,
    string Name,
    string Origin,
    string Scoring,
    bool TransitionsIncluded,
    int PlannedSegments,
    bool IsInterrupted,
    DateTimeOffset StartedAt,
    IReadOnlyList<ResultSegmentDto> Segments,
    Guid? WodId = null,
    Guid? ContestId = null,
    bool Scaled = false,
    bool Hidden = false);

/// <summary>A segment as it was done. <see cref="Machine"/> is empty for an activity without a machine, named in <see cref="Activity"/>.</summary>
public sealed record ResultSegmentDto(
    string? Machine,
    string? Activity,
    string Target,
    int TargetValue,
    DateTimeOffset StartedAt,
    int ElapsedMs,
    int Meters,
    int Calories,
    int AverageStrokeRate,
    int AverageWatts,
    int? AverageHeartRate = null,
    int? StrokeCount = null,
    int? DragFactor = null,
    int? MaximumWatts = null,
    int? MaximumHeartRate = null,
    bool IsPartial = false);

/// <summary>A result in a list: who, what and the score.</summary>
public sealed record ResultSummaryResponse(
    Guid Id,
    Guid UserId,
    string? DisplayName,
    Guid? BoxId,
    string Name,
    string Origin,
    string Scoring,
    DateTimeOffset StartedAt,
    bool IsFinished,
    int TotalTimeMs,
    int TotalMeters,
    int TotalCalories,
    int CompletedSegments,
    int PlannedSegments,
    int PartialWork,
    string Review,
    bool HasPhoto,
    Guid? WodId,
    bool Scaled = false,
    bool Hidden = false);

/// <summary>A result with its segments and, when it was typed in by hand, the coach's decision.</summary>
public sealed record ResultResponse(
    ResultSummaryResponse Summary,
    bool TransitionsIncluded,
    bool IsInterrupted,
    DateTimeOffset FinishedAt,
    int ActiveTimeMs,
    string? ReviewNote,
    DateTimeOffset? ReviewedAt,
    IReadOnlyList<ResultSegmentDto> Segments);

/// <summary>A page of results, newest first; ask for the next one with <c>before</c> = <see cref="Next"/>.</summary>
public sealed record ResultsPageResponse(IReadOnlyList<ResultSummaryResponse> Items, DateTimeOffset? Next);

/// <summary>A page of my results with their segments, newest first: to bring the history to a new phone.</summary>
public sealed record ResultsDetailPageResponse(IReadOnlyList<ResultResponse> Items, DateTimeOffset? Next);

/// <summary>Share a result with one of my boxes, or stop sharing it (empty).</summary>
public sealed record ShareResultRequest(Guid? BoxId);

public sealed record ReviewResultRequest(bool Approve, string? Note);

/// <summary>Keep my result out of every ranking (the box's, a challenge's, a contest's) or show it again.</summary>
public sealed record HideResultRequest(bool Hidden);

public static class ResultMachines
{
    public const string Row = "row";
    public const string Ski = "ski";
    public const string Bike = "bike";
}

public static class ResultOrigins
{
    public const string Monitor = "monitor";
    public const string Manual = "manual";
}

public static class ResultScorings
{
    public const string ForTime = "for_time";
    public const string Intervals = "intervals";
    public const string Amrap = "amrap";
    public const string Free = "free";
}

public static class ResultTargets
{
    public const string None = "none";
    public const string Meters = "meters";
    public const string Time = "time";
    public const string Calories = "calories";
}

public static class ResultReviews
{
    public const string NotNeeded = "not_needed";
    public const string Pending = "pending";
    public const string Approved = "approved";
    public const string Rejected = "rejected";
}
