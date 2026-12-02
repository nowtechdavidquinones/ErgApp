namespace ErgApp.Contracts.V1.Challenges;

/// <summary>
/// An accumulated challenge between two of the box's days (both included): <see cref="Metric"/> is
/// <see cref="ChallengeMetrics"/>, <see cref="Machines"/> uses the results' machine words, and <see cref="Goal"/>
/// (optional, per person) is in meters, calories or milliseconds. With <see cref="HideRanking"/> the athletes see only
/// their own progress until it ends.
/// </summary>
public sealed record ChallengeRequest(string Name, string? Description, DateOnly FirstDay, DateOnly LastDay, string Metric, IReadOnlyList<string> Machines, long? Goal, bool HideRanking = false);

/// <param name="BoxId">Empty for a global challenge, set by the platform for every box.</param>
public sealed record ChallengeResponse(Guid Id, Guid BoxId, string Name, string? Description, DateOnly FirstDay, DateOnly LastDay, string Metric, IReadOnlyList<string> Machines, long? Goal, bool HideRanking = false, bool IsGlobal = false, bool IsMember = false, int MemberCount = 0);

/// <summary>
/// The standings, the most first, with equal totals sharing a position; <see cref="Mine"/> is always there, with
/// no position until the caller has added something. <see cref="DaysLeft"/> counts today. While <see cref="Hidden"/>
/// the athlete sees only their own row, with position 0, and no position in <see cref="Mine"/>.
/// </summary>
/// <param name="AgeGroups">The box's age groups' codes, youngest first, for the filter.</param>
public sealed record ChallengeRankingResponse(ChallengeResponse Challenge, IReadOnlyList<ChallengeRankingRowResponse> Rows, ChallengeMineResponse Mine, int DaysLeft, bool Hidden = false, IReadOnlyList<string>? AgeGroups = null);

public sealed record ChallengeRankingRowResponse(int Position, Guid UserId, string DisplayName, string? Sex, string? AgeGroup, string? WeightClass, long Total, int Workouts);

public sealed record ChallengeMineResponse(int? Position, long Total, IReadOnlyList<MachineTotalResponse> ByMachine, int Workouts);

public sealed record MachineTotalResponse(string Machine, long Total);

public static class ChallengeMetrics
{
    public const string Meters = "meters";
    public const string Calories = "calories";
    public const string Time = "time";
}
