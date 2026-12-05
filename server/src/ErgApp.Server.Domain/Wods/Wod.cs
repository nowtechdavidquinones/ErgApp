using ErgApp.Server.Domain.Results;

namespace ErgApp.Server.Domain.Wods;

/// <summary>
/// A box's workout of the day, as a coach plans it: segments in order with their machine and target, how it is
/// scored, and notes. The app programs the monitors from it; a result counts for it only if it follows this plan.
/// </summary>
public sealed class Wod
{
    public const int MaximumTitleLength = 80;
    public const int MaximumDescriptionLength = 1000;
    public const int MaximumSegments = 100;

    /// <summary>The shortest and longest time a WOD can stay open: from a class of a few minutes to a couple of weeks.</summary>
    public static readonly TimeSpan ShortestWindow = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan LongestWindow = TimeSpan.FromDays(14);

    private static readonly TimeSpan s_longestRest = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan s_shortestCap = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan s_longestCap = TimeSpan.FromHours(2);

    private readonly List<WodSegment> _segments = [];

    private Wod()
    {
        Title = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid BoxId { get; private set; }

    /// <summary>The box's day it is listed under.</summary>
    public DateOnly Day { get; private set; }

    /// <summary>From when doing it counts (included).</summary>
    public DateTimeOffset OpensAt { get; private set; }

    /// <summary>Until when doing it counts (excluded): a class of a few hours, the day, or a few days, as the coach decides.</summary>
    public DateTimeOffset ClosesAt { get; private set; }

    public string Title { get; private set; }

    public WodKind Kind { get; private set; }

    public WodAttempts Attempts { get; private set; }

    /// <summary>Athletes see only their own result until it closes; coaches see the whole ranking.</summary>
    public bool HidesRankingUntilClosed { get; private set; }

    public string? Description { get; private set; }

    public ResultScoring Scoring { get; private set; }

    public bool TransitionsIncluded { get; private set; }

    /// <summary>The AMRAP's duration; empty for other workouts.</summary>
    public TimeSpan? TimeCap { get; private set; }

    public Guid CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyList<WodSegment> Segments => _segments;

    public static IReadOnlyList<string> Problems(WodInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        List<string> problems = [];
        if (string.IsNullOrWhiteSpace(input.Title) || input.Title.Trim().Length > MaximumTitleLength)
        {
            problems.Add("title");
        }

        if (input.Description?.Trim().Length > MaximumDescriptionLength)
        {
            problems.Add("description");
        }

        if (!Enum.IsDefined(input.Kind))
        {
            problems.Add("kind");
        }

        if (!Enum.IsDefined(input.Attempts))
        {
            problems.Add("attempts");
        }

        if (!Enum.IsDefined(input.Scoring) || input.Scoring == ResultScoring.Free)
        {
            problems.Add("scoring");
        }

        if (input.Scoring == ResultScoring.Amrap
            ? input.TimeCap is not TimeSpan cap || cap < s_shortestCap || cap > s_longestCap
            : input.TimeCap is not null)
        {
            problems.Add("time_cap");
        }

        IReadOnlyList<WodSegmentInput> segments = input.Segments ?? [];
        if (segments.Count is 0 or > MaximumSegments || segments.Any(segment => segment is null))
        {
            problems.Add("segment_count");
            return problems;
        }

        foreach (WodSegmentInput segment in segments)
        {
            problems.AddRange(SegmentProblems(segment));
        }

        return [.. problems.Distinct()];
    }

    /// <summary>Whether a WOD can stay open from one moment to the other.</summary>
    public static bool IsValidWindow(DateTimeOffset opensAt, DateTimeOffset closesAt)
        => closesAt - opensAt >= ShortestWindow && closesAt - opensAt <= LongestWindow;

    public static Wod Plan(Guid boxId, DateOnly day, DateTimeOffset opensAt, DateTimeOffset closesAt, WodInput input, Guid coachId, DateTimeOffset now)
    {
        Wod wod = new()
        {
            Id = Guid.NewGuid(),
            BoxId = boxId,
            CreatedBy = coachId,
            CreatedAt = now,
        };
        wod.Change(day, opensAt, closesAt, input, now);
        return wod;
    }

    /// <summary>Changes everything; the caller makes sure nobody has done it yet if the plan itself changes.</summary>
    public void Change(DateOnly day, DateTimeOffset opensAt, DateTimeOffset closesAt, WodInput input, DateTimeOffset now)
    {
        IReadOnlyList<string> problems = Problems(input);
        if (problems.Count > 0 || !IsValidWindow(opensAt, closesAt))
        {
            throw new ArgumentException($"The WOD cannot be planned: {string.Join(", ", problems)}.", nameof(input));
        }

        Day = day;
        OpensAt = ToSecond(opensAt);
        ClosesAt = ToSecond(closesAt);
        Title = input.Title!.Trim();
        Description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim();
        Kind = input.Kind;
        Attempts = input.Attempts;
        HidesRankingUntilClosed = input.HideRanking;
        Scoring = input.Scoring;
        TransitionsIncluded = TransitionsCount(input);
        TimeCap = input.TimeCap;
        UpdatedAt = now;
        _segments.Clear();
        for (int index = 0; index < input.Segments.Count; index++)
        {
            _segments.Add(WodSegment.From(Id, index + 1, input.Segments[index]));
        }
    }

    /// <summary>
    /// Whether a new plan is the same competition as this one, so results already done still stand: the same workout,
    /// the same kind and the same rule for attempts.
    /// </summary>
    public bool HasSamePlan(WodInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return Kind == input.Kind && Attempts == input.Attempts && Scoring == input.Scoring && TransitionsIncluded == TransitionsCount(input) && TimeCap == input.TimeCap && _segments.Count == input.Segments.Count
            && _segments.Zip(input.Segments).All(pair => PlanFollowing.SameWork(pair.First, pair.Second));
    }

    /// <summary>A result follows this WOD: same scoring, and each segment on the same machine with the same target.</summary>
    public bool IsFollowedBy(ResultInput result) => PlanFollowing.IsFollowedBy(Scoring, TransitionsIncluded, _segments, result);

    /// <summary>
    /// A result typed in by hand (the monitor's screen copied when Bluetooth failed) can count for it only when it is
    /// a single piece on one machine, for time, distance or calories: one photo of the monitor proves that, and a coach
    /// approves it. A WOD with more segments counts only what the monitor sent.
    /// </summary>
    public bool TakesTypedResults => Scoring == ResultScoring.ForTime
        && _segments is [{ Machine: not null, TargetKind: SegmentTargetKind.Meters or SegmentTargetKind.Time or SegmentTargetKind.Calories }];

    /// <summary>Done above the stroke rate cap of one of its segments: out of the WOD's ranking.</summary>
    public bool IsBrokenBy(ResultInput result) => PlanFollowing.BreaksRateCap(_segments, result);

    /// <summary>
    /// Once somebody has done it, the window can only stay open longer: it opens at the same moment and closes at the
    /// same moment or later, so nobody who already did it or was counting on doing it loses out.
    /// </summary>
    public bool AllowsWindowOnceDone(DateTimeOffset opensAt, DateTimeOffset closesAt)
        => ToSecond(opensAt) == OpensAt && ToSecond(closesAt) >= ClosesAt;

    /// <summary>Whether the ranking is still hidden from athletes at that moment.</summary>
    public bool RankingHiddenAt(DateTimeOffset moment) => HidesRankingUntilClosed && moment < ClosesAt;

    /// <summary>A result started at that moment counts for this WOD: only while it is open.</summary>
    public bool IsOpenAt(DateTimeOffset moment) => moment >= OpensAt && moment < ClosesAt;

    /// <summary>The plan as a coach would type it again: to copy the WOD to another day or reuse it from the library.</summary>
    public WodInput ToInput() => new(
        Title,
        Description,
        Scoring,
        TransitionsIncluded,
        TimeCap,
        [.. _segments.OrderBy(segment => segment.Position).Select(segment => new WodSegmentInput(
            segment.Machine,
            segment.Activity,
            segment.TargetKind,
            segment.TargetValue,
            segment.RestAfter,
            segment.TargetStrokeRate,
            segment.Note,
            segment.Movement,
            segment.LoadKilograms,
            segment.StrokeRateCap,
            segment.PaceKind,
            segment.PaceMs,
            segment.PaceMarginMs,
            segment.PowerKind,
            segment.PowerValue,
            segment.PowerMarginPercent))],
        Kind,
        Attempts,
        HidesRankingUntilClosed);

    /// <summary>A window is kept to the second, in UTC: every database stores that exactly, so it compares the same later.</summary>
    private static DateTimeOffset ToSecond(DateTimeOffset moment)
    {
        long ticks = moment.UtcTicks;
        return new DateTimeOffset(ticks - (ticks % TimeSpan.TicksPerSecond), TimeSpan.Zero);
    }

    private static bool TransitionsCount(WodInput input) => PlanFollowing.TransitionsCount(input);

    internal static IEnumerable<string> SegmentProblems(WodSegmentInput segment)
    {
        if (segment.RestAfter is TimeSpan rest && (rest < TimeSpan.Zero || rest > s_longestRest))
        {
            yield return "rest";
        }

        if (segment.Note?.Trim().Length > WodSegment.MaximumNoteLength)
        {
            yield return "note";
        }

        if (segment.Machine is not ErgMachine machine)
        {
            // An activity off the machines (run 400 m, 15 burpees, a 40 kg snatch): a distance, a time, repetitions or
            // nothing; starting the next machine ends it, or the athlete does.
            bool sensibleTarget = segment.TargetKind switch
            {
                SegmentTargetKind.None => true,
                SegmentTargetKind.Meters => segment.TargetValue is >= 1 and <= 50_000,
                SegmentTargetKind.Time => segment.TargetValue is >= 1_000 and <= 35_999_000,
                SegmentTargetKind.Repetitions => segment.TargetValue is >= 1 and <= 9_999,
                _ => false,
            };
            if (string.IsNullOrWhiteSpace(segment.Activity) || segment.Activity.Trim().Length > ResultSegment.MaximumActivityLength
                || !sensibleTarget || segment.TargetStrokeRate is not null || segment.StrokeRateCap is not null || segment.PaceKind is not null || segment.PaceMs is not null
                || segment.PaceMarginMs is not null || segment.PowerKind is not null || segment.PowerValue is not null || segment.PowerMarginPercent is not null
                || !Movements.IsCode(segment.Movement)
                || segment.LoadKilograms is <= 0 or > Movements.MaximumLoadKilograms)
            {
                yield return "activity";
            }

            yield break;
        }

        if (!Enum.IsDefined(machine))
        {
            yield return "machine";
            yield break;
        }

        if (segment.Movement is not null || segment.LoadKilograms is not null)
        {
            yield return "target";
        }

        // What a Concept2 monitor accepts for a programmed piece.
        bool allowed = segment.TargetKind switch
        {
            SegmentTargetKind.Meters => segment.TargetValue >= 100 && segment.TargetValue <= (machine == ErgMachine.Bike ? 100_000 : 50_000),
            SegmentTargetKind.Time => segment.TargetValue >= 20_000 && segment.TargetValue <= 35_999_000,
            SegmentTargetKind.Calories => segment.TargetValue is >= 1 and <= 999,
            _ => false,
        };
        if (!allowed)
        {
            yield return "target";
        }

        int highestRate = machine switch { ErgMachine.Bike => 150, ErgMachine.Ski => 100, _ => 60 };
        if (segment.TargetStrokeRate is int rate && (rate < 10 || rate > highestRate))
        {
            yield return "stroke_rate";
        }

        if (segment.StrokeRateCap is int cap && (cap < 10 || cap > highestRate || (segment.TargetStrokeRate is int aimed && aimed > cap)))
        {
            yield return "stroke_rate_cap";
        }

        if (!SensiblePace(segment))
        {
            yield return "pace";
        }

        if (!SensiblePower(segment))
        {
            yield return "power";
        }
    }

    /// <summary>
    /// No target power, or a whole one and never with a target pace: 20 to 2000 W, or 30 to 200 % of the athlete's FTP,
    /// with a margin of 1 to 20 % of the target (5 when left out).
    /// </summary>
    private static bool SensiblePower(WodSegmentInput segment)
    {
        if (segment.PowerKind is null && segment.PowerValue is null && segment.PowerMarginPercent is null)
        {
            return true;
        }

        bool alone = segment.PaceKind is null && segment.PaceMs is null && segment.PaceMarginMs is null;
        bool margin = segment.PowerMarginPercent is null or (>= 1 and <= 20);
        return alone && margin && segment.PowerValue is int value && segment.PowerKind switch
        {
            PowerKind.Watts => value is >= 20 and <= 2_000,
            PowerKind.FromFtp => value is >= 30 and <= 200,
            _ => false,
        };
    }

    /// <summary>
    /// No target pace, or a whole one: a pace of 0:50 to 9:59 in tenths, or up to a minute either side of the
    /// athlete's 2000 m in whole seconds, with a margin of 1 to 10 whole seconds (2 when left out).
    /// </summary>
    private static bool SensiblePace(WodSegmentInput segment)
    {
        if (segment.PaceKind is null && segment.PaceMs is null && segment.PaceMarginMs is null)
        {
            return true;
        }

        bool margin = segment.PaceMarginMs is null or (>= 1_000 and <= 10_000) && (segment.PaceMarginMs ?? 0) % 1_000 == 0;
        return margin && segment.PaceMs is int value && segment.PaceKind switch
        {
            PaceKind.Fixed => value is >= 50_000 and <= 599_000 && value % 100 == 0,
            PaceKind.FromBest2K => value is >= -60_000 and <= 60_000 && value % 1_000 == 0,
            _ => false,
        };
    }
}

/// <summary>A WOD as a coach sends it, before it is checked.</summary>
public sealed record WodInput(
    string? Title,
    string? Description,
    ResultScoring Scoring,
    bool TransitionsIncluded,
    TimeSpan? TimeCap,
    IReadOnlyList<WodSegmentInput> Segments,
    WodKind Kind = WodKind.Daily,
    WodAttempts Attempts = WodAttempts.Best,
    bool HideRanking = false);

public sealed record WodSegmentInput(
    ErgMachine? Machine,
    string? Activity,
    SegmentTargetKind TargetKind,
    int TargetValue,
    TimeSpan? RestAfter = null,
    int? TargetStrokeRate = null,
    string? Note = null,
    string? Movement = null,
    double? LoadKilograms = null,
    int? StrokeRateCap = null,
    PaceKind? PaceKind = null,
    int? PaceMs = null,
    int? PaceMarginMs = null,
    PowerKind? PowerKind = null,
    int? PowerValue = null,
    int? PowerMarginPercent = null);

/// <summary>How a machine segment's target power is set, instead of a pace; only a guide, it never changes a ranking.</summary>
public enum PowerKind
{
    /// <summary>Watts, the same for everyone.</summary>
    Watts = 1,

    /// <summary>A percentage of each athlete's FTP on that machine.</summary>
    FromFtp = 2,
}

/// <summary>How a machine segment's target pace is set; only a guide, it never changes a ranking.</summary>
public enum PaceKind
{
    /// <summary>A pace per 500 m (1000 m on the bike), the same for everyone.</summary>
    Fixed = 1,

    /// <summary>Each athlete's best 2000 m pace on that machine plus or minus some milliseconds.</summary>
    FromBest2K = 2,
}
