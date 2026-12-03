namespace ErgApp.Contracts.V1.Results;

/// <summary>
/// A workout the app recorded. <see cref="Id"/> is made by the app when the workout ends, so sending it again (a retry
/// after losing the connection) never creates a second copy. Times are in milliseconds; the server works out the
/// totals and the score itself. A result for the box's WOD (<see cref="WodId"/>) must be shared with that box, follow
/// its plan and be done on its day or the six days after. <see cref="Scaled"/> says it was done scaled, not as
/// prescribed (Rx): rankings put Rx first and can show one division only. <see cref="Hidden"/> keeps it out of every
/// ranking from the start. <see cref="Signature"/> is <see cref="ResultSignatures"/>'s content signed with the key of
/// the phone that signed in (ECDSA P-256, SHA-256, base64).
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
    bool Hidden = false,
    string? Signature = null);

/// <summary>
/// A segment as it was done. <see cref="Machine"/> is empty for an activity without a machine, named in
/// <see cref="Activity"/>, with its catalogue code in <see cref="Movement"/> (burpee, snatch...), its load in kilograms
/// and, when it is counted in repetitions, how many were done. <see cref="Technique"/> is how the strokes went on a
/// machine, as <see cref="StrokeTechniques"/> writes it; older apps send none.
/// </summary>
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
    bool IsPartial = false,
    string? Movement = null,
    double? LoadKg = null,
    int? Repetitions = null,
    string? Trace = null,
    string? Technique = null);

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
    bool Hidden = false,
    IReadOnlyList<string>? Suspicions = null,
    bool HasSignature = false,
    bool BrokeRateCap = false,
    bool Archived = false);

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

/// <summary>A coach of the box says a flagged result is fine, or takes it out of the rankings (<see cref="Valid"/> false).</summary>
public sealed record ResultVerdictRequest(bool Valid, string? Note);

/// <summary>The public key of the phone that signed in (P-256, SubjectPublicKeyInfo, base64); once per session.</summary>
public sealed record DeviceKeyRequest(string PublicKey);

/// <summary>Keep my result out of every ranking (the box's, a challenge's, a contest's) or show it again.</summary>
public sealed record HideResultRequest(bool Hidden);

/// <summary>A coach takes a result of the box out of everything in it, or puts it back.</summary>
public sealed record ArchiveResultRequest(bool Archived);

/// <summary>A coach gives a result of the box to the member who actually did it.</summary>
public sealed record TransferResultRequest(Guid UserId);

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

    /// <summary>Repetitions of an activity off the machines (15 burpees).</summary>
    public const string Repetitions = "reps";
}

public static class ResultReviews
{
    public const string NotNeeded = "not_needed";
    public const string Pending = "pending";
    public const string Approved = "approved";
    public const string Rejected = "rejected";
    public const string Disqualified = "disqualified";
}

/// <summary>
/// What looked wrong in a result read from a monitor; a coach of its box decides. <see cref="NotSigned"/> and
/// <see cref="BadSignature"/>: it did not come signed by the phone that signed in.
/// </summary>
public static class ResultSuspicions
{
    public const string WattsPace = "watts_pace";
    public const string RecordPace = "record_pace";
    public const string Strokes = "strokes";
    public const string StrokeLength = "stroke_length";
    public const string MaximumWatts = "max_watts";
    public const string HeartRate = "heart_rate";
    public const string NotSigned = "unsigned";
    public const string BadSignature = "bad_signature";
    public const string Trace = "trace";
}
