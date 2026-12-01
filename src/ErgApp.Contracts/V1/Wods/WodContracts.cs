namespace ErgApp.Contracts.V1.Wods;

/// <summary>
/// A WOD as a coach plans it: the box's day, segments in order and how it is scored (<c>for_time</c>, <c>intervals</c>
/// or <c>amrap</c> with its <see cref="TimeCapMs"/>). Machines, targets and scorings use the words of the results
/// contracts. Intervals never count the changes of machine and an AMRAP always does.
/// </summary>
public sealed record WodRequest(
    DateOnly Day,
    string Title,
    string? Description,
    string Scoring,
    bool TransitionsIncluded,
    int? TimeCapMs,
    IReadOnlyList<WodSegmentDto> Segments);

/// <summary>A segment of the plan: a machine with its target (meters, milliseconds or calories), or a named activity without one.</summary>
public sealed record WodSegmentDto(
    string? Machine,
    string? Activity,
    string Target,
    int TargetValue,
    int? RestAfterMs = null,
    int? TargetStrokeRate = null,
    string? Note = null);

public sealed record WodResponse(
    Guid Id,
    Guid BoxId,
    DateOnly Day,
    string Title,
    string? Description,
    string Scoring,
    bool TransitionsIncluded,
    int? TimeCapMs,
    IReadOnlyList<WodSegmentDto> Segments);

/// <summary>
/// The WOD's ranking with the filters applied (sex, age, weight class, origin), best first. Equal scores share a
/// position. <see cref="Mine"/> is the caller's row when they are in it.
/// </summary>
public sealed record WodRankingResponse(WodResponse Wod, IReadOnlyList<WodRankingRowResponse> Rows, WodRankingRowResponse? Mine);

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
    int TotalCalories);
