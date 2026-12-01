namespace ErgApp.Contracts.V1.Challenges;

/// <summary>
/// An accumulated challenge between two of the box's days (both included): <see cref="Metric"/> is
/// <see cref="ChallengeMetrics"/>, <see cref="Machines"/> uses the results' machine words, and <see cref="Goal"/>
/// (optional, per person) is in meters, calories or milliseconds.
/// </summary>
public sealed record ChallengeRequest(string Name, string? Description, DateOnly FirstDay, DateOnly LastDay, string Metric, IReadOnlyList<string> Machines, long? Goal);

public sealed record ChallengeResponse(Guid Id, Guid BoxId, string Name, string? Description, DateOnly FirstDay, DateOnly LastDay, string Metric, IReadOnlyList<string> Machines, long? Goal);

/// <summary>
/// The standings, the most first, with equal totals sharing a position; <see cref="Mine"/> is always there, with
/// no position until the caller has added something. <see cref="DaysLeft"/> counts today.
/// </summary>
public sealed record ChallengeRankingResponse(ChallengeResponse Challenge, IReadOnlyList<ChallengeRankingRowResponse> Rows, ChallengeMineResponse Mine, int DaysLeft);

public sealed record ChallengeRankingRowResponse(int Position, Guid UserId, string DisplayName, string? Sex, string? AgeGroup, string? WeightClass, long Total, int Workouts);

public sealed record ChallengeMineResponse(int? Position, long Total, IReadOnlyList<MachineTotalResponse> ByMachine, int Workouts);

public sealed record MachineTotalResponse(string Machine, long Total);

public static class ChallengeMetrics
{
    public const string Meters = "meters";
    public const string Calories = "calories";
    public const string Time = "time";
}
