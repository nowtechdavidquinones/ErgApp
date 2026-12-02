using ErgApp.Server.Domain.Results;

namespace ErgApp.Server.Domain.Challenges;

/// <summary>
/// A box's accumulated challenge («Noviembre 100 km»): between two of the box's days, everything its members do on the
/// chosen machines and share with the box adds up (WODs, their own workouts, free sessions, and results typed in by
/// hand once a coach approves them), in meters, calories or time.
/// </summary>
public sealed class Challenge
{
    public const int MaximumNameLength = 80;
    public const int MaximumDescriptionLength = 1000;
    public const int LongestInDays = 366;

    private Challenge()
    {
        Name = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>The box it belongs to; empty for a global challenge, open to every athlete who signs up.</summary>
    public Guid? BoxId { get; private set; }

    public bool IsGlobal => BoxId is null;

    private readonly List<ChallengeMember> _members = [];

    /// <summary>Who signed up for a global challenge; a box's challenge counts its members instead.</summary>
    public IReadOnlyList<ChallengeMember> Members => _members;

    public string Name { get; private set; }

    public string? Description { get; private set; }

    public DateOnly FirstDay { get; private set; }

    /// <summary>Included.</summary>
    public DateOnly LastDay { get; private set; }

    public ChallengeMetric Metric { get; private set; }

    public ChallengeMachines Machines { get; private set; }

    /// <summary>Each person's goal, if there is one: meters, calories or milliseconds.</summary>
    public long? Goal { get; private set; }

    /// <summary>Athletes see only their own progress until it ends; coaches see the whole ranking.</summary>
    public bool HidesRankingUntilEnd { get; private set; }

    public Guid CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static IReadOnlyList<string> Problems(ChallengeInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        List<string> problems = [];
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Trim().Length > MaximumNameLength)
        {
            problems.Add("name");
        }

        if (input.Description?.Trim().Length > MaximumDescriptionLength)
        {
            problems.Add("description");
        }

        if (input.LastDay < input.FirstDay || input.LastDay.DayNumber - input.FirstDay.DayNumber >= LongestInDays)
        {
            problems.Add("days");
        }

        if (!Enum.IsDefined(input.Metric))
        {
            problems.Add("metric");
        }

        if (input.Machines == ChallengeMachines.None || (input.Machines & ~ChallengeMachines.All) != 0)
        {
            problems.Add("machines");
        }

        long highest = input.Metric switch
        {
            ChallengeMetric.Calories => 10_000_000,
            ChallengeMetric.Time => 3_600_000_000_000,
            _ => 100_000_000,
        };
        if (input.Goal is long goal && (goal <= 0 || goal > highest))
        {
            problems.Add("goal");
        }

        return problems;
    }

    public static Challenge Open(Guid boxId, ChallengeInput input, Guid coachId, DateTimeOffset now)
    {
        Challenge challenge = new()
        {
            Id = Guid.NewGuid(),
            BoxId = boxId,
            CreatedBy = coachId,
            CreatedAt = now,
        };
        challenge.Change(input, now);
        return challenge;
    }

    /// <summary>A challenge for every box, set by a platform admin: athletes sign up to be in it.</summary>
    public static Challenge OpenGlobal(ChallengeInput input, Guid adminId, DateTimeOffset now)
    {
        Challenge challenge = new()
        {
            Id = Guid.NewGuid(),
            BoxId = null,
            CreatedBy = adminId,
            CreatedAt = now,
        };
        challenge.Change(input, now);
        return challenge;
    }

    public bool HasMember(Guid userId) => _members.Any(member => member.UserId == userId);

    /// <summary>Signs someone up for a global challenge; nothing for a box's or when already in it.</summary>
    public bool Join(Guid userId, DateTimeOffset now)
    {
        if (!IsGlobal || HasMember(userId))
        {
            return false;
        }

        _members.Add(ChallengeMember.For(Id, userId, now));
        return true;
    }

    public bool Leave(Guid userId) => _members.RemoveAll(member => member.UserId == userId) > 0;

    /// <summary>Anything can change at any time: the standings are always worked out again from the results.</summary>
    public void Change(ChallengeInput input, DateTimeOffset now)
    {
        IReadOnlyList<string> problems = Problems(input);
        if (problems.Count > 0)
        {
            throw new ArgumentException($"The challenge cannot be set up: {string.Join(", ", problems)}.", nameof(input));
        }

        Name = input.Name!.Trim();
        Description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim();
        FirstDay = input.FirstDay;
        LastDay = input.LastDay;
        Metric = input.Metric;
        Machines = input.Machines;
        Goal = input.Goal;
        HidesRankingUntilEnd = input.HideRanking;
        UpdatedAt = now;
    }

    /// <summary>
    /// Once it has started, a change may only correct the name and notes, or end it later: what counts, from when, the
    /// machines and the goal stay, so nobody's work done so far counts differently.
    /// </summary>
    public bool AllowsChangeOnceStarted(ChallengeInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return input.FirstDay == FirstDay && input.LastDay >= LastDay && input.Metric == Metric && input.Machines == Machines && input.Goal == Goal;
    }

    /// <summary>Whether the ranking is still hidden from athletes on that day of the box.</summary>
    public bool RankingHiddenOn(DateOnly day) => HidesRankingUntilEnd && day <= LastDay;

    public bool Counts(ErgMachine machine) => Machines.HasFlag(machine switch
    {
        ErgMachine.Row => ChallengeMachines.Row,
        ErgMachine.Ski => ChallengeMachines.Ski,
        _ => ChallengeMachines.Bike,
    });

    /// <summary>What a segment adds: nothing unless it was on one of the challenge's machines.</summary>
    public long ValueOf(ResultSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        if (segment.Machine is not ErgMachine machine || !Counts(machine))
        {
            return 0;
        }

        return Metric switch
        {
            ChallengeMetric.Calories => segment.Calories,
            ChallengeMetric.Time => (long)Math.Round(segment.Elapsed.TotalMilliseconds),
            _ => segment.Meters,
        };
    }
}

public enum ChallengeMetric
{
    Meters = 0,
    Calories = 1,
    Time = 2,
}

[Flags]
public enum ChallengeMachines
{
    None = 0,
    Row = 1,
    Ski = 2,
    Bike = 4,
    All = Row | Ski | Bike,
}

public sealed record ChallengeInput(string? Name, string? Description, DateOnly FirstDay, DateOnly LastDay, ChallengeMetric Metric, ChallengeMachines Machines, long? Goal, bool HideRanking = false);

/// <summary>Someone signed up for a global challenge, since that moment.</summary>
public sealed class ChallengeMember
{
    private ChallengeMember()
    {
    }

    public Guid ChallengeId { get; private set; }

    public Guid UserId { get; private set; }

    public DateTimeOffset JoinedAt { get; private set; }

    internal static ChallengeMember For(Guid challengeId, Guid userId, DateTimeOffset now) => new() { ChallengeId = challengeId, UserId = userId, JoinedAt = now };
}
