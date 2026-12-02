using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Cloud;

public enum CloudWodKind
{
    Daily,
    Extra,
}

/// <summary>Which result counts in the WOD's ranking: the best while it is open, or only the first.</summary>
public enum CloudWodAttempts
{
    Best,
    First,
}

/// <summary>
/// A box's WOD as the app shows and runs it. Its plan is the coach's, read-only: the athlete can start it or save a
/// copy of their own, never change it. Empty when this version of the app cannot run it. With
/// <see cref="HidesRanking"/> athletes see only their own result until it closes.
/// </summary>
public sealed record CloudWod(
    Guid Id,
    Guid BoxId,
    DateOnly Day,
    string Title,
    string? Description,
    CloudWodKind Kind,
    CloudWodAttempts Attempts,
    DateTimeOffset OpensAt,
    DateTimeOffset ClosesAt,
    WorkoutPlan? Plan,
    bool HidesRanking = false)
{
    public bool IsOpenAt(DateTimeOffset moment) => moment >= OpensAt && moment < ClosesAt;
}

/// <summary>The ranking's filters, in the server's words; empty means everybody. <see cref="Division"/> is <c>rx</c> or <c>scaled</c>.</summary>
public sealed record CloudRankingFilter(string? Sex = null, string? AgeGroup = null, string? WeightClass = null, string? Origin = null, string? Division = null);

public sealed record CloudRankingRow(
    int Position,
    Guid UserId,
    string DisplayName,
    bool IsManual,
    bool IsFinished,
    TimeSpan TotalTime,
    int CompletedSegments,
    int PartialWork,
    int TotalMeters,
    int TotalCalories)
{
    /// <summary>The result itself, to like it.</summary>
    public Guid ResultId { get; init; }

    public int Likes { get; init; }

    public bool LikedByMe { get; init; }

    /// <summary>Done scaled, not as prescribed.</summary>
    public bool IsScaled { get; init; }
}

/// <summary>
/// The ranking, Rx first and best first, and the caller's own row when they are in it. While <see cref="Hidden"/>
/// the rows are only the caller's own, with position 0.
/// </summary>
/// <param name="AgeGroups">The box's age groups' codes, youngest first, for the filter.</param>
public sealed record CloudWodStanding(IReadOnlyList<CloudRankingRow> Rows, CloudRankingRow? Mine, bool Hidden = false, IReadOnlyList<string>? AgeGroups = null);

/// <summary>The box's WODs on the server.</summary>
public interface ICloudWods
{
    /// <summary>The WODs open right now, the daily one first.</summary>
    Task<IReadOnlyList<CloudWod>> OpenAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken);

    Task<CloudWodStanding> RankingAsync(Uri server, string accessToken, Guid boxId, Guid wodId, CloudRankingFilter filter, CancellationToken cancellationToken);
}

/// <summary>The last WODs the phone got, so they can be seen and done without network.</summary>
public interface IWodCache
{
    Task SaveAsync(Guid boxId, IReadOnlyList<CloudWod> wods, CancellationToken cancellationToken);

    Task<IReadOnlyList<CloudWod>> LoadAsync(Guid boxId, CancellationToken cancellationToken);
}
