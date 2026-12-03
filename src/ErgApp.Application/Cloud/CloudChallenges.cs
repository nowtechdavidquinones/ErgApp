using ErgApp.Domain.Machines;

namespace ErgApp.Application.Cloud;

public enum CloudChallengeMetric
{
    Meters,
    Calories,
    Time,
}

/// <summary>A box's challenge: everything done on its machines between its days adds up.</summary>
public sealed record CloudChallenge(
    Guid Id,
    Guid BoxId,
    string Name,
    string? Description,
    DateOnly FirstDay,
    DateOnly LastDay,
    CloudChallengeMetric Metric,
    IReadOnlyList<MachineType> Machines,
    long? Goal,
    bool HidesRanking = false,
    bool IsGlobal = false,
    bool IsMember = false,
    int MemberCount = 0);

/// <summary>Meters, calories or milliseconds, as the challenge counts.</summary>
public sealed record CloudChallengeRow(int Position, Guid UserId, string DisplayName, long Total, int Workouts);

public sealed record CloudChallengeStanding(
    CloudChallenge Challenge,
    IReadOnlyList<CloudChallengeRow> Rows,
    int? MyPosition,
    long MyTotal,
    IReadOnlyDictionary<MachineType, long> MyByMachine,
    int MyWorkouts,
    int DaysLeft,
    bool Hidden = false,
    IReadOnlyList<string>? AgeGroups = null);

/// <summary>What the rankings filter by: sex, birth year (for the age group) and weight class, as Concept2 does.</summary>
/// <summary>What the athlete says about themselves to be ranked, and the nickname the box's screen shows instead of their name.</summary>
public sealed record CloudProfile(string? Sex, int? BirthYear, string? WeightClass, string? Nickname = null);

public interface ICloudChallenges
{
    Task<IReadOnlyList<CloudChallenge>> ListAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken);

    Task<CloudChallengeStanding> StandingAsync(Uri server, string accessToken, Guid boxId, Guid challengeId, CloudRankingFilter filter, CancellationToken cancellationToken);

    Task<CloudProfile> ProfileAsync(Uri server, string accessToken, CancellationToken cancellationToken);

    Task SaveProfileAsync(Uri server, string accessToken, CloudProfile profile, CancellationToken cancellationToken);
}
