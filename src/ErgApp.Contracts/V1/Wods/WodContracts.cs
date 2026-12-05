namespace ErgApp.Contracts.V1.Wods;

/// <summary>
/// A WOD as a coach plans it: the box's day, segments in order and how it is scored (<c>for_time</c>, <c>intervals</c>
/// or <c>amrap</c> with its <see cref="TimeCapMs"/>). Machines, targets and scorings use the words of the results
/// contracts. Intervals never count the changes of machine and an AMRAP always does.
/// Doing it counts only while it is open: the whole <see cref="Day"/> in the box, or from <see cref="OpensAt"/> to
/// <see cref="ClosesAt"/> (both or neither; from a quarter of an hour to two weeks), for a class or a weekend.
/// <see cref="Kind"/> is <c>daily</c> (one per day in the box, the default) or <c>extra</c>; <see cref="Attempts"/> is
/// <c>best</c> (do it again while open, the best counts; the default) or <c>first</c> (the first result counts).
/// With <see cref="HideRanking"/> the athletes see only their own result until it closes; coaches see everything.
/// Once somebody has done it only the title and notes can change, and it can close later.
/// </summary>
public sealed record WodRequest(
    DateOnly Day,
    string Title,
    string? Description,
    string Scoring,
    bool TransitionsIncluded,
    int? TimeCapMs,
    IReadOnlyList<WodSegmentDto> Segments,
    DateTimeOffset? OpensAt = null,
    DateTimeOffset? ClosesAt = null,
    string? Kind = null,
    string? Attempts = null,
    bool HideRanking = false);

/// <summary>
/// A segment of the plan: a machine with its target (meters, milliseconds or calories), or a named activity off the
/// machines with a distance, a time, repetitions or nothing, its catalogue code (<see cref="Movement"/>) and load.
/// A machine segment may carry a target pace (<see cref="PaceKind"/>, see <see cref="PaceKinds"/>): <see cref="PaceMs"/>
/// is the pace per 500 m (1000 m on the bike) or the milliseconds added to the athlete's 2000 m pace, with a margin.
/// Or, instead, a target power (<see cref="PowerKind"/>, see <see cref="PowerKinds"/>): <see cref="PowerValue"/> is the
/// watts or the percentage of the athlete's FTP, with a margin as a percentage of the target. Apps that do not know
/// these fields leave them out, and an app that does not understand a kind just shows no guide.
/// </summary>
public sealed record WodSegmentDto(
    string? Machine,
    string? Activity,
    string Target,
    int TargetValue,
    int? RestAfterMs = null,
    int? TargetStrokeRate = null,
    string? Note = null,
    string? Movement = null,
    double? LoadKg = null,
    int? StrokeRateCap = null,
    string? PaceKind = null,
    int? PaceMs = null,
    int? PaceMarginMs = null,
    string? PowerKind = null,
    int? PowerValue = null,
    int? PowerMarginPercent = null);

public static class PowerKinds
{
    /// <summary>Watts written down, the same for everyone.</summary>
    public const string Watts = "watts";

    /// <summary>A percentage of each athlete's FTP on that machine.</summary>
    public const string FromFtp = "ftp";
}

public static class PaceKinds
{
    /// <summary>A pace written down, the same for everyone.</summary>
    public const string Fixed = "fixed";

    /// <summary>Each athlete's best 2000 m pace on that machine, plus or minus some seconds.</summary>
    public const string FromBest2K = "best2k";
}

public sealed record WodResponse(
    Guid Id,
    Guid BoxId,
    DateOnly Day,
    string Title,
    string? Description,
    string Scoring,
    bool TransitionsIncluded,
    int? TimeCapMs,
    IReadOnlyList<WodSegmentDto> Segments,
    DateTimeOffset OpensAt,
    DateTimeOffset ClosesAt,
    string Kind,
    string Attempts,
    bool HideRanking = false);

public static class WodKinds
{
    public const string Daily = "daily";
    public const string Extra = "extra";
}

/// <summary>The ranking's <c>division</c> filter: as prescribed or scaled; without it, both, Rx first.</summary>
public static class WodDivisions
{
    public const string Rx = "rx";
    public const string Scaled = "scaled";
}

public static class WodAttemptRules
{
    public const string Best = "best";
    public const string First = "first";
}

/// <summary>
/// The WOD's ranking with the filters applied (sex, age, weight class, origin, division), Rx before scaled and best
/// first. Equal scores share a position. <see cref="Mine"/> is the caller's row when they are in it. While
/// <see cref="Hidden"/> the caller sees only their own row, with position 0.
/// </summary>
/// <param name="AgeGroups">The box's age groups' codes, youngest first, for the filter.</param>
public sealed record WodRankingResponse(WodResponse Wod, IReadOnlyList<WodRankingRowResponse> Rows, WodRankingRowResponse? Mine, bool Hidden = false, IReadOnlyList<string>? AgeGroups = null);

public sealed record WodRankingRowResponse(
    int Position,
    Guid UserId,
    string DisplayName,
    string? Sex,
    string? AgeGroup,
    string? WeightClass,
    Guid ResultId,
    string Origin,
    bool IsFinished,
    int TotalTimeMs,
    int CompletedSegments,
    int PartialWork,
    int TotalMeters,
    int TotalCalories,
    int Likes = 0,
    bool LikedByMe = false,
    bool Scaled = false);

/// <summary>Copies the WODs of the week starting <see cref="FromMonday"/> to the week starting <see cref="ToMonday"/> (both Mondays).</summary>
public sealed record CopyWeekRequest(DateOnly FromMonday, DateOnly ToMonday);

/// <summary>The WODs planned by a copy, and how many daily ones were left out because their day already had one.</summary>
public sealed record CopyWeekResponse(IReadOnlyList<WodResponse> Copied, int Skipped);
