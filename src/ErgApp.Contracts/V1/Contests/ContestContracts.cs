using ErgApp.Contracts.V1.Wods;

namespace ErgApp.Contracts.V1.Contests;

/// <summary>
/// A contest between friends as its creator sends it: the workout (as for a WOD), the rule for attempts and when it
/// is open. Only results read from the monitor count in it.
/// </summary>
public sealed record ContestRequest(
    string Title,
    string? Description,
    string Scoring,
    bool TransitionsIncluded,
    int? TimeCapMs,
    IReadOnlyList<WodSegmentDto> Segments,
    DateTimeOffset OpensAt,
    DateTimeOffset ClosesAt,
    string? Attempts = null);

/// <summary>
/// A workout shared by link (as for a WOD): it becomes a contest open for seven days from now, the best attempt
/// counting, that people join only through its link.
/// </summary>
public sealed record ShareWorkoutRequest(
    string Title,
    string? Description,
    string Scoring,
    bool TransitionsIncluded,
    int? TimeCapMs,
    IReadOnlyList<WodSegmentDto> Segments);

/// <summary>The letters of a shared workout's link, as they come in the link.</summary>
public sealed record JoinSharedRequest(string Invite);

/// <summary>
/// A contest as those in it see it; <see cref="Code"/> is what friends type in to join (empty for a shared workout,
/// which only its link opens). <see cref="Invite"/> and <see cref="InviteExpiresAt"/> go only to the creator of a
/// shared workout while its link lets people in; apps that do not know these fields leave them out.
/// </summary>
public sealed record ContestResponse(
    Guid Id,
    string Code,
    string Title,
    string? Description,
    string Scoring,
    bool TransitionsIncluded,
    int? TimeCapMs,
    IReadOnlyList<WodSegmentDto> Segments,
    DateTimeOffset OpensAt,
    DateTimeOffset ClosesAt,
    string Attempts,
    bool IsMine,
    int MemberCount,
    bool IsGlobal = false,
    bool IsMember = true,
    bool IsShared = false,
    string? Invite = null,
    DateTimeOffset? InviteExpiresAt = null);

/// <summary>Where a shared workout's link points: the page on the server that opens it in the app.</summary>
public static class SharedLinks
{
    public const string Path = "/s/";
}

/// <summary>The code a friend shared; case, spaces and dashes do not matter.</summary>
public sealed record JoinContestRequest(string Code);

public sealed record ContestRankingRowResponse(
    int Position,
    Guid UserId,
    string DisplayName,
    Guid ResultId,
    bool IsFinished,
    int TotalTimeMs,
    int CompletedSegments,
    int PartialWork,
    int TotalMeters,
    int TotalCalories,
    int Likes = 0,
    bool LikedByMe = false);

/// <summary>The ranking, the caller's row when they have done it, and the names of those who have not yet.</summary>
public sealed record ContestRankingResponse(
    ContestResponse Contest,
    IReadOnlyList<ContestRankingRowResponse> Rows,
    ContestRankingRowResponse? Mine,
    IReadOnlyList<string> Waiting);
