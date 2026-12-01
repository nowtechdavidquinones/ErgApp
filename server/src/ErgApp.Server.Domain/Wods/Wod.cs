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

        if (segments.All(segment => segment.Machine is null))
        {
            problems.Add("needs_machine");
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
            && _segments.Zip(input.Segments).All(pair => pair.First.SameWorkAs(pair.Second));
    }

    /// <summary>A result follows this WOD: same scoring, and each segment on the same machine with the same target.</summary>
    public bool IsFollowedBy(ResultInput result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Scoring != Scoring || result.TransitionsIncluded != TransitionsIncluded || result.PlannedSegments != _segments.Count)
        {
            return false;
        }

        IReadOnlyList<SegmentInput> done = result.Segments ?? [];
        if (Scoring != ResultScoring.Amrap && done.Count > _segments.Count)
        {
            return false;
        }

        for (int index = 0; index < done.Count; index++)
        {
            WodSegment planned = _segments[index % _segments.Count];
            if (!planned.IsDoneBy(done[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Once somebody has done it, the window can only stay open longer: it opens at the same moment and closes at the
    /// same moment or later, so nobody who already did it or was counting on doing it loses out.
    /// </summary>
    public bool AllowsWindowOnceDone(DateTimeOffset opensAt, DateTimeOffset closesAt)
        => ToSecond(opensAt) == OpensAt && ToSecond(closesAt) >= ClosesAt;

    /// <summary>A result started at that moment counts for this WOD: only while it is open.</summary>
    public bool IsOpenAt(DateTimeOffset moment) => moment >= OpensAt && moment < ClosesAt;

    /// <summary>A window is kept to the second, in UTC: every database stores that exactly, so it compares the same later.</summary>
    private static DateTimeOffset ToSecond(DateTimeOffset moment)
    {
        long ticks = moment.UtcTicks;
        return new DateTimeOffset(ticks - (ticks % TimeSpan.TicksPerSecond), TimeSpan.Zero);
    }

    /// <summary>Intervals never count the changes of machine, an AMRAP always does, a for-time workout as the coach says.</summary>
    private static bool TransitionsCount(WodInput input)
        => input.Scoring != ResultScoring.Intervals && (input.Scoring == ResultScoring.Amrap || input.TransitionsIncluded);

    private static IEnumerable<string> SegmentProblems(WodSegmentInput segment)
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
            // An activity off the machines (run 400 m, burpees for a minute): a distance or a time to say how much, or
            // nothing; the athlete ends it by starting the next machine.
            bool sensibleTarget = segment.TargetKind switch
            {
                SegmentTargetKind.None => true,
                SegmentTargetKind.Meters => segment.TargetValue is >= 1 and <= 50_000,
                SegmentTargetKind.Time => segment.TargetValue is >= 1_000 and <= 35_999_000,
                _ => false,
            };
            if (string.IsNullOrWhiteSpace(segment.Activity) || segment.Activity.Trim().Length > ResultSegment.MaximumActivityLength
                || !sensibleTarget || segment.TargetStrokeRate is not null)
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

        if (segment.TargetStrokeRate is int rate && (rate < 10 || rate > (machine switch { ErgMachine.Bike => 150, ErgMachine.Ski => 100, _ => 60 })))
        {
            yield return "stroke_rate";
        }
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
    WodAttempts Attempts = WodAttempts.Best);

public sealed record WodSegmentInput(
    ErgMachine? Machine,
    string? Activity,
    SegmentTargetKind TargetKind,
    int TargetValue,
    TimeSpan? RestAfter = null,
    int? TargetStrokeRate = null,
    string? Note = null);
