using ErgApp.Server.Domain.Athletes;
using ErgApp.Server.Domain.Results;
using ErgApp.Server.Domain.Wods;

namespace ErgApp.Server.Application.Live;

/// <summary>How the athletes of a live session start.</summary>
public enum LiveMode
{
    /// <summary>Each one when they arrive: the WOD's ranking fills up and the screen shows who is training now.</summary>
    Free = 0,

    /// <summary>Everybody at once, after the coach's countdown: one lane (up to 12) or one card (up to 24) each.</summary>
    Together = 1,

    /// <summary>Several «together» starts in a row of up to 12 lanes: a regatta or a competition of a day.</summary>
    Heats = 2,
}

/// <summary>Where the current start is. A free session stays waiting until it closes.</summary>
public enum LivePhase
{
    Waiting = 0,

    /// <summary>The phones of the start program their monitor and say they are ready.</summary>
    Preparing = 1,

    /// <summary>Ten seconds on the server's clock; rowing now is a false start.</summary>
    Countdown = 2,

    Racing = 3,

    /// <summary>The start is over: its places, the next start and the WOD's ranking.</summary>
    HeatDone = 4,

    /// <summary>The podium; nobody joins or sends anything any more.</summary>
    Closed = 5,
}

/// <summary>What the box's screen shows, chosen by the server so every screen shows the same.</summary>
public enum LiveView
{
    /// <summary>The WOD's provisional ranking and a strip of who is training now.</summary>
    Day = 0,

    /// <summary>A card per athlete, when more than 12 are going at once.</summary>
    Cards = 1,

    /// <summary>A lane per athlete of the start, with their boat.</summary>
    Race = 2,

    /// <summary>The places of the start that ended, who goes next and the WOD's ranking.</summary>
    Between = 3,

    Podium = 4,
}

/// <summary>Why a live action cannot be done.</summary>
public enum LiveProblem
{
    None = 0,
    NotJoined,
    Full,
    WrongPhase,
    Closed,
    InvalidHeats,
}

/// <summary>The limits of a live session: what a box's screen can show and the server keeps in memory.</summary>
public static class LiveRules
{
    public const int MaximumLanes = 12;
    public const int MaximumTogether = 24;
    public const int MaximumFree = 100;
    public const int MaximumHeats = 30;
    public const int MaximumScreens = 4;
    public const int MaximumOpenPerBox = 3;
    public const int MaximumSessions = 500;

    public static readonly TimeSpan Countdown = TimeSpan.FromSeconds(10);

    /// <summary>Without a sample for this long an athlete shows «no signal»; their workout is still being recorded.</summary>
    public static readonly TimeSpan SignalLost = TimeSpan.FromSeconds(5);

    /// <summary>In a free session, how long after their last sample someone is still «training now».</summary>
    public static readonly TimeSpan StillTraining = TimeSpan.FromSeconds(30);

    /// <summary>In a free session, how long someone who finished stays in the «now» strip.</summary>
    public static readonly TimeSpan FinishedShown = TimeSpan.FromMinutes(2);

    /// <summary>In a free session, someone silent this long leaves it, to make room.</summary>
    public static readonly TimeSpan Forgotten = TimeSpan.FromMinutes(30);

    public static readonly TimeSpan LongestOpen = TimeSpan.FromHours(12);

    /// <summary>A closed session shows its podium this long, then it is forgotten with its screens.</summary>
    public static readonly TimeSpan KeptAfterClosing = TimeSpan.FromMinutes(30);
}

/// <summary>
/// What an athlete's phone sends every second while they train in a live session: never stored, only shown. The
/// official ranking still comes from the signed result the phone uploads at the end, so a made-up sample changes
/// nothing. <see cref="Progress"/> is the part of the plan done (0 to 1), worked out by the phone that knows it.
/// </summary>
public sealed record LiveSample(
    bool Started,
    bool Finished,
    ErgMachine? Machine,
    int SegmentIndex,
    int SegmentCount,
    string? Station,
    int ElapsedMs,
    int Meters,
    int Calories,
    int? PaceMs,
    int? Watts,
    int? StrokeRate,
    int? HeartRate,
    int? HeartZone,
    double Progress,
    bool OverRateCap,
    double? SegmentShare = null)
{
    public const int MaximumStationLength = 40;

    /// <summary>Why the sample cannot be shown; empty when it can.</summary>
    public IReadOnlyList<string> Problems()
    {
        List<string> problems = [];
        if (Machine is ErgMachine machine && !Enum.IsDefined(machine))
        {
            problems.Add("machine");
        }

        if (SegmentCount is < 1 or > 100 || SegmentIndex < 0 || SegmentIndex >= SegmentCount)
        {
            problems.Add("segment");
        }

        if (Station is not null && (Station.Length > MaximumStationLength || Station.Any(char.IsControl)))
        {
            problems.Add("station");
        }

        if (ElapsedMs is < 0 or > 86_400_000 || Meters is < 0 or > 1_000_000 || Calories is < 0 or > 99_999)
        {
            problems.Add("work");
        }

        if (PaceMs is < 30_000 or > 1_800_000 || Watts is < 0 or > 3_000 || StrokeRate is < 0 or > 250)
        {
            problems.Add("numbers");
        }

        if (HeartRate is < 0 or > 250 || HeartZone is < 1 or > 5)
        {
            problems.Add("heart");
        }

        if (double.IsNaN(Progress) || Progress is < 0 or > 1 || SegmentShare is double share && (double.IsNaN(share) || share is < 0 or > 1))
        {
            problems.Add("progress");
        }

        return problems;
    }
}

/// <summary>Who is in a live session, with the name the box's screen shows and the group they are ranked in.</summary>
public sealed class LiveParticipant
{
    internal LiveParticipant(Guid userId, string name, Sex? sex, string? ageBand, DateTimeOffset joinedAt, long order)
    {
        UserId = userId;
        Name = name;
        Sex = sex;
        AgeBand = ageBand;
        JoinedAt = joinedAt;
        Order = order;
    }

    public Guid UserId { get; }

    public string Name { get; }

    public Sex? Sex { get; }

    public string? AgeBand { get; }

    public DateTimeOffset JoinedAt { get; }

    /// <summary>Their start; always the first outside a session by heats.</summary>
    public int Heat { get; internal set; } = 1;

    /// <summary>Their place in the start's lanes: the lower, the nearer the first lane.</summary>
    internal long Order { get; set; }

    public bool Ready { get; internal set; }

    public bool FalseStart { get; internal set; }

    public LiveSample? Last { get; internal set; }

    public DateTimeOffset? LastSeenAt { get; internal set; }

    public DateTimeOffset? FinishedAt { get; internal set; }

    /// <summary>When their membership of the box was last checked: samples come every second, the check every minute.</summary>
    internal DateTimeOffset CheckedAt { get; set; }

    internal void ResetRace()
    {
        Ready = false;
        FalseStart = false;
        Last = null;
        LastSeenAt = null;
        FinishedAt = null;
    }
}

/// <summary>How a start ended, from the live numbers: only shown, never a ranking.</summary>
public sealed record HeatResult(int Number, IReadOnlyList<HeatPlace> Places);

public sealed record HeatPlace(int Position, Guid UserId, string Name, bool Finished, bool FalseStart, int ElapsedMs, int Meters, int Calories);

/// <summary>An athlete of a start, copied out of the session: who, their group, their start and lane.</summary>
public sealed record LiveEntry(Guid UserId, string Name, Sex? Sex, string? AgeBand, int Heat, int Lane, bool Ready);

/// <summary>
/// An athlete as the screen shows them right now, copied out of the session; position 0 when positions mean nothing
/// (a free session, or before the start).
/// </summary>
public sealed record LiveRow(
    LiveEntry Athlete,
    int Position,
    bool Signal,
    bool Finished,
    bool FalseStart,
    LiveSample? Last,
    int? GapMeters,
    int? GapMs);

/// <summary>A start and who is in it, in lane order.</summary>
public sealed record LiveHeat(int Number, IReadOnlyList<LiveEntry> Athletes, bool Done);

/// <summary>A live session at one moment, taken under its lock so it can be read and sent without it.</summary>
public sealed record LiveSessionView(
    Guid Id,
    Guid BoxId,
    LiveWod Wod,
    LiveMode Mode,
    int Lanes,
    LivePhase Phase,
    LiveView View,
    DateTimeOffset ServerNow,
    DateTimeOffset? StartsAt,
    DateTimeOffset OpenedAt,
    DateTimeOffset? ClosedAt,
    int CurrentHeat,
    int HeatCount,
    IReadOnlyList<LiveRow> Athletes,
    IReadOnlyList<LiveHeat> Heats,
    HeatResult? LastHeat,
    int Participants)
{
    /// <summary>Everyone in the session, whether training yet or not, in the order they joined (by heat and lane in a race): for the coach.</summary>
    public IReadOnlyList<LiveEntry> Inside { get; init; } = [];
}

/// <summary>What a live session keeps of its WOD, taken when it opens: its pieces in order, for the course on the screen.</summary>
public sealed record LiveWod(Guid Id, string Title, ResultScoring Scoring, int Segments, DateTimeOffset ClosesAt, IReadOnlyList<ErgMachine> Machines, IReadOnlyList<LivePiece> Pieces);

/// <summary>
/// A piece of the WOD as the screen draws it: on which machine or which movement, its target, and how long it
/// usually takes, so each piece gets its share of the lane (500 m of row is longer than 10 burpees). Only a drawing:
/// the times are rough, the race is decided by the athletes.
/// </summary>
public sealed record LivePiece(ErgMachine? Machine, string? Movement, string Activity, SegmentTargetKind TargetKind, int TargetValue, int EstimateMs)
{
    /// <summary>A piece without a target, or one that cannot be told: a minute.</summary>
    private const int Unknown = 60_000;

    public static LivePiece Of(WodSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        return new LivePiece(segment.Machine, segment.Movement, segment.Activity ?? string.Empty, segment.TargetKind, segment.TargetValue, Estimate(segment));
    }

    /// <summary>
    /// Rough times of an average box athlete: row 2:00 per 500 m, ski 2:10, bike 2:00 per 1000 m, 15 to 20 calories a
    /// minute; running 5:00 per km, a carry or sled about a metre and a half a second, a repetition 3 seconds.
    /// </summary>
    private static int Estimate(WodSegment segment)
    {
        double value = segment.TargetValue;
        double milliseconds = (segment.Machine, segment.TargetKind) switch
        {
            (_, SegmentTargetKind.Time) => value,
            (ErgMachine.Bike, SegmentTargetKind.Meters) => value * 120,
            (ErgMachine.Ski, SegmentTargetKind.Meters) => value * 260,
            (not null, SegmentTargetKind.Meters) => value * 240,
            (ErgMachine.Bike, SegmentTargetKind.Calories) => value * 3_000,
            (not null, SegmentTargetKind.Calories) => value * 4_000,
            (null, SegmentTargetKind.Meters) when segment.Movement is "run" or "shuttle_run" => value * 300,
            (null, SegmentTargetKind.Meters) => value * 1_500,
            (null, SegmentTargetKind.Repetitions) => value * 3_000,
            _ => Unknown,
        };
        return (int)Math.Clamp(milliseconds, 1_000, 36_000_000);
    }
}

/// <summary>A row of the WOD's ranking as the box's screen shows it: the screen name and the group, nothing else personal.</summary>
public sealed record LiveBoardRow(
    int Position,
    Guid UserId,
    string Name,
    bool Scaled,
    Sex? Sex,
    string? AgeBand,
    bool IsFinished,
    TimeSpan TotalTime,
    int CompletedSegments,
    int PartialWork,
    int TotalMeters,
    int TotalCalories);

/// <summary>Where an athlete stands in a live session, for their phone.</summary>
public sealed record LiveMe(
    Guid SessionId,
    Guid WodId,
    LiveMode Mode,
    LivePhase Phase,
    DateTimeOffset ServerNow,
    DateTimeOffset? StartsAt,
    int Heat,
    int CurrentHeat,
    bool MyTurn,
    bool Ready,
    bool FalseStart);

/// <summary>A live session in the box's list.</summary>
public sealed record LiveSummary(Guid Id, Guid WodId, string WodTitle, LiveMode Mode, LivePhase Phase, int Participants, bool Joined, DateTimeOffset OpenedAt);

/// <summary>A screen paired with a live session (its token is never shown again).</summary>
public sealed record ScreenView(Guid Id, DateTimeOffset PairedAt);

/// <summary>Everything the box's screen and the coach see of a live session.</summary>
public sealed record LiveSnapshot(LiveSessionView Session, IReadOnlyList<LiveBoardRow> Ranking, bool RankingHidden, IReadOnlyList<ScreenView> Screens);
