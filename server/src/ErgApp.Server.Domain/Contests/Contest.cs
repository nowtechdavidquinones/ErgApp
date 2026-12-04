using ErgApp.Server.Domain.Results;
using ErgApp.Server.Domain.Wods;

namespace ErgApp.Server.Domain.Contests;

/// <summary>
/// A contest between friends: someone picks a workout and a window, shares a code, and whoever joins does the same
/// workout while it is open; the ranking shows who did it best. Only its creator changes or removes it, and once
/// somebody has done it the workout, the rule for attempts and the opening are frozen: it can only close later.
/// A shared workout is one made by sharing a workout: open for seven days from then, joined only through a link
/// that lasts a day and only its creator renews (its code lets nobody in).
/// </summary>
public sealed class Contest
{
    public const int MaximumMembers = 50;

    /// <summary>The letters of a shared workout's link.</summary>
    public const int InviteLength = 12;

    /// <summary>How long a shared workout stays open, always.</summary>
    public static readonly TimeSpan SharedWindow = TimeSpan.FromDays(7);

    /// <summary>How long a shared workout's link lets people in.</summary>
    public static readonly TimeSpan InviteLifetime = TimeSpan.FromHours(24);

    /// <summary>A global WOD is open to every athlete of the platform who signs up.</summary>
    public const int MaximumGlobalMembers = 100_000;
    public const int CodeLength = 8;

    /// <summary>From a quick race of a quarter of an hour to a month-long duel.</summary>
    public static readonly TimeSpan ShortestWindow = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan LongestWindow = TimeSpan.FromDays(31);

    private readonly List<ContestSegment> _segments = [];
    private readonly List<ContestMember> _members = [];

    private Contest()
    {
        Title = string.Empty;
        Code = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>Who created it: the only one who changes or removes it.</summary>
    public Guid OwnerId { get; private set; }

    /// <summary>
    /// A WOD for every box, set by a platform admin: anyone signs up with a tap (no code), and only results read from
    /// the monitor and signed by the phone count. Nobody in a box can change it.
    /// </summary>
    public bool IsGlobal { get; private set; }

    /// <summary>What friends type in to join: random, unambiguous letters and digits.</summary>
    public string Code { get; private set; }

    /// <summary>Made by sharing a workout: seven days, joined only through its link.</summary>
    public bool IsShared { get; private set; }

    /// <summary>The shared workout's current link; it lets people in until <see cref="InviteExpiresAt"/>.</summary>
    public string? Invite { get; private set; }

    public DateTimeOffset? InviteExpiresAt { get; private set; }

    public string Title { get; private set; }

    public string? Description { get; private set; }

    public WodAttempts Attempts { get; private set; }

    public ResultScoring Scoring { get; private set; }

    public bool TransitionsIncluded { get; private set; }

    public TimeSpan? TimeCap { get; private set; }

    public DateTimeOffset OpensAt { get; private set; }

    public DateTimeOffset ClosesAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyList<ContestSegment> Segments => _segments;

    public IReadOnlyList<ContestMember> Members => _members;

    /// <summary>The workout's problems (as for a WOD) and the window's.</summary>
    public static IReadOnlyList<string> Problems(WodInput plan, DateTimeOffset opensAt, DateTimeOffset closesAt)
    {
        List<string> problems = [.. Wod.Problems(plan)];
        if (closesAt - opensAt < ShortestWindow || closesAt - opensAt > LongestWindow)
        {
            problems.Add("window");
        }

        return problems;
    }

    public static Contest Create(Guid ownerId, string code, DateTimeOffset opensAt, DateTimeOffset closesAt, WodInput plan, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Length != CodeLength)
        {
            throw new ArgumentException("A contest needs its code.", nameof(code));
        }

        Contest contest = new()
        {
            Id = Guid.NewGuid(),
            OwnerId = ownerId,
            Code = code,
            CreatedAt = now,
        };
        contest.Change(opensAt, closesAt, plan, now);
        contest._members.Add(ContestMember.For(contest.Id, ownerId, now));
        return contest;
    }

    /// <summary>A shared workout: open from now for seven days, the best attempt counting, with a link for a day.</summary>
    public static Contest CreateShared(Guid ownerId, string code, string invite, WodInput plan, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(plan);
        Contest contest = Create(ownerId, code, now, now + SharedWindow, plan with { Attempts = WodAttempts.Best }, now);
        contest.IsShared = true;
        contest.Renew(invite, now);
        return contest;
    }

    /// <summary>A new link for a shared workout: the last one stops letting people in.</summary>
    public void Renew(string invite, DateTimeOffset now)
    {
        if (!IsShared || string.IsNullOrWhiteSpace(invite) || invite.Length != InviteLength)
        {
            throw new InvalidOperationException("Only a shared workout has a link, of its own length.");
        }

        Invite = invite;
        DateTimeOffset expires = ToSecond(now + InviteLifetime);
        InviteExpiresAt = expires < ClosesAt ? expires : ClosesAt;
    }

    /// <summary>The link lets people in now: it is this one, it has not run out and the workout is still open.</summary>
    public bool Admits(string invite, DateTimeOffset now)
        => IsShared && Invite is string current && InviteExpiresAt is DateTimeOffset expires && now < expires && !IsClosedAt(now)
            && System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(System.Text.Encoding.ASCII.GetBytes(current), System.Text.Encoding.ASCII.GetBytes(invite));

    /// <summary>The link while it still lets people in; none once it has run out.</summary>
    public string? InviteAt(DateTimeOffset now)
        => IsShared && InviteExpiresAt is DateTimeOffset expires && now < expires && !IsClosedAt(now) ? Invite : null;

    /// <summary>A global WOD set by a platform admin, who is not in it unless they sign up like anyone else.</summary>
    public static Contest CreateGlobal(Guid adminId, string code, DateTimeOffset opensAt, DateTimeOffset closesAt, WodInput plan, DateTimeOffset now)
    {
        Contest contest = Create(adminId, code, opensAt, closesAt, plan, now);
        contest._members.Clear();
        contest.IsGlobal = true;
        return contest;
    }

    /// <summary>Changes everything; the caller makes sure nobody has done it yet if the workout itself changes.</summary>
    public void Change(DateTimeOffset opensAt, DateTimeOffset closesAt, WodInput plan, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(plan);
        IReadOnlyList<string> problems = Problems(plan, opensAt, closesAt);
        if (problems.Count > 0)
        {
            throw new ArgumentException($"The contest cannot be set: {string.Join(", ", problems)}.", nameof(plan));
        }

        OpensAt = ToSecond(opensAt);
        ClosesAt = ToSecond(closesAt);
        Title = plan.Title!.Trim();
        Description = string.IsNullOrWhiteSpace(plan.Description) ? null : plan.Description.Trim();
        Attempts = plan.Attempts;
        Scoring = plan.Scoring;
        TransitionsIncluded = PlanFollowing.TransitionsCount(plan);
        TimeCap = plan.TimeCap;
        UpdatedAt = now;
        _segments.Clear();
        for (int index = 0; index < plan.Segments.Count; index++)
        {
            _segments.Add(ContestSegment.From(Id, index + 1, plan.Segments[index]));
        }
    }

    /// <summary>The same contest: the same workout and the same rule for attempts, so what was done still stands.</summary>
    public bool HasSamePlan(WodInput plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return Attempts == plan.Attempts && Scoring == plan.Scoring && TransitionsIncluded == PlanFollowing.TransitionsCount(plan) && TimeCap == plan.TimeCap
            && _segments.Count == plan.Segments.Count && _segments.Zip(plan.Segments).All(pair => PlanFollowing.SameWork(pair.First, pair.Second));
    }

    /// <summary>Once somebody has done it, it opens at the same moment and closes at the same moment or later.</summary>
    public bool AllowsWindowOnceDone(DateTimeOffset opensAt, DateTimeOffset closesAt)
        => ToSecond(opensAt) == OpensAt && ToSecond(closesAt) >= ClosesAt;

    /// <summary>A shared workout keeps its seven days: the same opening and closing.</summary>
    public bool KeepsSharedWindow(DateTimeOffset opensAt, DateTimeOffset closesAt)
        => !IsShared || (ToSecond(opensAt) == OpensAt && ToSecond(closesAt) == ClosesAt);

    public bool IsFollowedBy(ResultInput result) => PlanFollowing.IsFollowedBy(Scoring, TransitionsIncluded, _segments, result);

    /// <summary>Done above the stroke rate cap of one of its segments: out of the contest's ranking.</summary>
    public bool IsBrokenBy(ResultInput result) => PlanFollowing.BreaksRateCap(_segments, result);

    public bool IsOpenAt(DateTimeOffset moment) => moment >= OpensAt && moment < ClosesAt;

    public bool IsClosedAt(DateTimeOffset moment) => moment >= ClosesAt;

    public bool IsOwnedBy(Guid userId) => OwnerId == userId;

    public bool HasMember(Guid userId) => _members.Any(member => member.UserId == userId);

    public bool IsFull => _members.Count >= (IsGlobal ? MaximumGlobalMembers : MaximumMembers);

    /// <summary>Joins someone; false when it is full. Joining again changes nothing.</summary>
    public bool Join(Guid userId, DateTimeOffset now)
    {
        if (HasMember(userId))
        {
            return true;
        }

        if (IsFull)
        {
            return false;
        }

        _members.Add(ContestMember.For(Id, userId, now));
        return true;
    }

    /// <summary>Someone who is not its creator leaves; what they did stays theirs, outside the contest's ranking.</summary>
    public bool Leave(Guid userId)
        => userId != OwnerId && _members.RemoveAll(member => member.UserId == userId) > 0;

    private static DateTimeOffset ToSecond(DateTimeOffset moment)
    {
        long ticks = moment.UtcTicks;
        return new DateTimeOffset(ticks - (ticks % TimeSpan.TicksPerSecond), TimeSpan.Zero);
    }
}

/// <summary>One segment of a contest's workout.</summary>
public sealed class ContestSegment : IPlannedSegment
{
    private ContestSegment()
    {
    }

    public Guid ContestId { get; private set; }

    public int Position { get; private set; }

    public ErgMachine? Machine { get; private set; }

    public string? Activity { get; private set; }

    public SegmentTargetKind TargetKind { get; private set; }

    public int TargetValue { get; private set; }

    public TimeSpan? RestAfter { get; private set; }

    public int? TargetStrokeRate { get; private set; }

    public string? Note { get; private set; }

    /// <summary>The catalogue's code of an activity off the machines, when it is one of them.</summary>
    public string? Movement { get; private set; }

    /// <summary>The load of an activity off the machines, in kilograms.</summary>
    public double? LoadKilograms { get; private set; }

    /// <summary>The highest average stroke rate allowed on the machine.</summary>
    public int? StrokeRateCap { get; private set; }

    /// <summary>How the target pace is set, if there is one: a guide for the athlete, never a rule of the ranking.</summary>
    public PaceKind? PaceKind { get; private set; }

    /// <summary>The pace per 500 m (1000 m on the bike), or the milliseconds added to the athlete's 2000 m pace.</summary>
    public int? PaceMs { get; private set; }

    /// <summary>How far from the target pace still counts as on pace, either side.</summary>
    public int? PaceMarginMs { get; private set; }

    /// <summary>How the target power is set, if there is one instead of a pace: a guide, never a rule of the ranking.</summary>
    public PowerKind? PowerKind { get; private set; }

    /// <summary>The watts, or the percentage of the athlete's FTP.</summary>
    public int? PowerValue { get; private set; }

    /// <summary>How far from the target power still counts as on target, either side, as a percentage of it.</summary>
    public int? PowerMarginPercent { get; private set; }

    internal static ContestSegment From(Guid contestId, int position, WodSegmentInput input) => new()
    {
        ContestId = contestId,
        Position = position,
        Machine = input.Machine,
        Activity = input.Machine is null ? input.Activity!.Trim() : null,
        TargetKind = input.TargetKind,
        TargetValue = input.TargetKind == SegmentTargetKind.None ? 0 : input.TargetValue,
        RestAfter = input.RestAfter is TimeSpan rest && rest > TimeSpan.Zero ? rest : null,
        TargetStrokeRate = input.TargetStrokeRate,
        Note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim(),
        Movement = input.Machine is null ? input.Movement : null,
        LoadKilograms = input.Machine is null ? input.LoadKilograms : null,
        StrokeRateCap = input.Machine is null ? null : input.StrokeRateCap,
        PaceKind = input.Machine is null || input.PaceMs is null ? null : input.PaceKind,
        PaceMs = input.Machine is null || input.PaceKind is null ? null : input.PaceMs,
        PaceMarginMs = input.Machine is null || input.PaceKind is null || input.PaceMs is null ? null : input.PaceMarginMs ?? 2_000,
        PowerKind = input.Machine is null || input.PowerValue is null ? null : input.PowerKind,
        PowerValue = input.Machine is null || input.PowerKind is null ? null : input.PowerValue,
        PowerMarginPercent = input.Machine is null || input.PowerKind is null || input.PowerValue is null ? null : input.PowerMarginPercent ?? 5,
    };
}

/// <summary>Someone in a contest, since they joined.</summary>
public sealed class ContestMember
{
    private ContestMember()
    {
    }

    public Guid ContestId { get; private set; }

    public Guid UserId { get; private set; }

    public DateTimeOffset JoinedAt { get; private set; }

    internal static ContestMember For(Guid contestId, Guid userId, DateTimeOffset now) => new() { ContestId = contestId, UserId = userId, JoinedAt = now };
}
