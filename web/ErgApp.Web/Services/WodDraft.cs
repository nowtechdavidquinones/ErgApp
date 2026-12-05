using System.Globalization;

using ErgApp.Contracts.V1.Results;
using ErgApp.Contracts.V1.Wods;
using ErgApp.Domain.Workouts;
using ErgApp.Web.Resources;

namespace ErgApp.Web.Services;

/// <summary>
/// A WOD being written in the panel, with its workout: a list of segments (machines, running or movements of the
/// catalogue), as the app builds them. It becomes the same request the app sends, so the server checks it the same.
/// </summary>
public sealed class WodDraft
{
    public Guid? Id { get; set; }

    public DateOnly Day { get; set; } = DateOnly.FromDateTime(DateTime.Today);

    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string Kind { get; set; } = WodKinds.Daily;

    public string Attempts { get; set; } = WodAttemptRules.Best;

    public string Scoring { get; set; } = ResultScorings.ForTime;

    public bool TransitionsIncluded { get; set; } = true;

    /// <summary>The cap of a for-time WOD, or the minutes of an AMRAP, as m:ss.</summary>
    public string TimeCap { get; set; } = string.Empty;

    /// <summary>Open all day (as the app's «Todo el día»), or between two moments.</summary>
    public bool AllDay { get; set; } = true;

    public DateTime OpensAt { get; set; } = DateTime.Today.AddHours(6);

    public DateTime ClosesAt { get; set; } = DateTime.Today.AddHours(23).AddMinutes(59);

    public bool HideRanking { get; set; }

    /// <summary>
    /// The workout as the phone's editor writes it: blocks of segments, each done so many rounds. A WOD travels as
    /// one list, so the blocks are spread out when it is sent (<see cref="Sequence"/>).
    /// </summary>
    public List<BlockDraft> Blocks { get; } = [];

    /// <summary>Every segment in the order the athlete does them, rounds spread out.</summary>
    public IEnumerable<SegmentDraft> Sequence => Blocks.SelectMany(block => Enumerable.Range(0, block.Rounds).SelectMany(_ => block.Segments));

    public int SegmentCount => Blocks.Sum(block => block.Segments.Count * block.Rounds);

    /// <summary>Just a workout (a plan's session): its title, notes, scoring and segments, as one block of one round.</summary>
    public static WodDraft ForWorkout(string title, string? description, string scoring, bool transitionsIncluded, int? timeCapMs, IEnumerable<WodSegmentDto> segments)
    {
        WodDraft draft = new()
        {
            Title = title,
            Description = description,
            Scoring = scoring,
            TransitionsIncluded = transitionsIncluded,
            TimeCap = timeCapMs is int cap ? Format.Time(cap) : string.Empty,
        };
        BlockDraft block = new();
        block.Segments.AddRange(segments.Select(SegmentDraft.From));
        draft.Blocks.Add(block);
        return draft;
    }

    /// <summary>A copy to change on its own: the same workout, block by block.</summary>
    public WodDraft Copy()
    {
        WodDraft copy = new()
        {
            Id = Id,
            Day = Day,
            Title = Title,
            Description = Description,
            Kind = Kind,
            Attempts = Attempts,
            Scoring = Scoring,
            TransitionsIncluded = TransitionsIncluded,
            TimeCap = TimeCap,
            AllDay = AllDay,
            OpensAt = OpensAt,
            ClosesAt = ClosesAt,
            HideRanking = HideRanking,
        };
        copy.Blocks.AddRange(Blocks.Select(block => block.Copy()));
        return copy;
    }

    public static WodDraft From(WodResponse wod)
    {
        ArgumentNullException.ThrowIfNull(wod);
        WodDraft draft = new()
        {
            Id = wod.Id,
            Day = wod.Day,
            Title = wod.Title,
            Description = wod.Description,
            Kind = wod.Kind,
            Attempts = wod.Attempts,
            Scoring = wod.Scoring,
            TransitionsIncluded = wod.TransitionsIncluded,
            TimeCap = wod.TimeCapMs is int cap ? Format.Time(cap) : string.Empty,
            AllDay = false,
            OpensAt = wod.OpensAt.LocalDateTime,
            ClosesAt = wod.ClosesAt.LocalDateTime,
            HideRanking = wod.HideRanking,
        };
        // As the phone opens a WOD: its list as one block of one round.
        BlockDraft block = new();
        block.Segments.AddRange(wod.Segments.Select(SegmentDraft.From));
        draft.Blocks.Add(block);
        return draft;
    }

    /// <summary>
    /// A new WOD with the plan of another, for another day: the same title, notes, kind, rules and segments. A WOD open
    /// the whole day stays so; one with its own hours keeps them on the new day.
    /// </summary>
    public static WodDraft CopyOf(WodResponse wod, DateOnly day)
    {
        WodDraft draft = From(wod);
        int shift = day.DayNumber - wod.Day.DayNumber;
        draft.Id = null;
        draft.Day = day;
        draft.AllDay = wod.ClosesAt - wod.OpensAt == TimeSpan.FromDays(1);
        draft.OpensAt = draft.AllDay ? day.ToDateTime(new TimeOnly(6, 0)) : wod.OpensAt.LocalDateTime.AddDays(shift);
        draft.ClosesAt = draft.AllDay ? day.ToDateTime(new TimeOnly(23, 59)) : wod.ClosesAt.LocalDateTime.AddDays(shift);
        return draft;
    }

    /// <summary>A machine segment of so many meters, as the editor's quick buttons add, at the end of that block (the last one by default).</summary>
    public void AddMachine(string machine, int meters, int? block = null)
        => BlockFor(block).Segments.Add(new SegmentDraft { Kind = SegmentDraft.MachineKind, Machine = machine, Target = ResultTargets.Meters, Value = meters.ToString(CultureInfo.InvariantCulture) });

    /// <summary>A segment off the machines, running 400 m to start with.</summary>
    public void AddMovement(int? block = null)
        => BlockFor(block).Segments.Add(new SegmentDraft { Kind = SegmentDraft.MovementKind, Movement = Movements.Run, Target = ResultTargets.Meters, Value = "400" });

    public void AddBlock() => Blocks.Add(new BlockDraft());

    public void DuplicateBlock(int at) => Blocks.Insert(at + 1, Blocks[at].Copy());

    public void MoveBlock(int at, int by) => MoveWithin(Blocks, at, by);

    public void RemoveBlock(int at) => Blocks.RemoveAt(at);

    public void Duplicate(int block, int at) => Blocks[block].Segments.Insert(at + 1, Blocks[block].Segments[at].Copy());

    public void Move(int block, int at, int by) => MoveWithin(Blocks[block].Segments, at, by);

    /// <summary>Takes a segment out; a block left empty goes too, unless it is the only one.</summary>
    public void Remove(int block, int at)
    {
        Blocks[block].Segments.RemoveAt(at);
        if (Blocks[block].Segments.Count == 0 && Blocks.Count > 1)
        {
            Blocks.RemoveAt(block);
        }
    }

    /// <summary>A new WOD for that day, open all day; the window, if wanted, from 6:00 to 23:59.</summary>
    public static WodDraft ForDay(DateOnly day) => new()
    {
        Day = day,
        OpensAt = day.ToDateTime(new TimeOnly(6, 0)),
        ClosesAt = day.ToDateTime(new TimeOnly(23, 59)),
    };

    private BlockDraft BlockFor(int? index)
    {
        if (Blocks.Count == 0)
        {
            Blocks.Add(new BlockDraft());
        }

        return Blocks[Math.Clamp(index ?? Blocks.Count - 1, 0, Blocks.Count - 1)];
    }

    private static void MoveWithin<T>(List<T> list, int at, int by)
    {
        int to = at + by;
        if (to < 0 || to >= list.Count)
        {
            return;
        }

        T item = list[at];
        list.RemoveAt(at);
        list.Insert(to, item);
    }

    /// <summary>The request for the server, or what to fix first.</summary>
    public bool TryBuild(out WodRequest? request, out string? problem)
    {
        request = null;
        problem = null;
        if (string.IsNullOrWhiteSpace(Title))
        {
            problem = WebTexts.DraftNoTitle;
            return false;
        }

        if (SegmentCount == 0)
        {
            problem = WebTexts.DraftNoSegments;
            return false;
        }

        int? cap = null;
        if (TimeCap.Trim().Length > 0)
        {
            if (!Format.TryReadTime(TimeCap, out int read))
            {
                problem = Scoring == ResultScorings.Amrap ? WebTexts.DraftAmrapMinutes : WebTexts.DraftTimeCap;
                return false;
            }

            cap = read;
        }
        else if (Scoring == ResultScorings.Amrap)
        {
            problem = WebTexts.DraftAmrapNeedsMinutes;
            return false;
        }

        List<WodSegmentDto> written = [];
        int number = 0;
        foreach (BlockDraft block in Blocks)
        {
            if (block.Rounds is < BlockDraft.LeastRounds or > BlockDraft.MostRounds)
            {
                problem = WebTexts.EditorRoundsRange;
                return false;
            }

            foreach (SegmentDraft draft in block.Segments)
            {
                number++;
                if (!draft.TryBuild(out WodSegmentDto? segment, out string? segmentProblem))
                {
                    problem = Text.Format(WebTexts.DraftSegmentProblem, number, segmentProblem);
                    return false;
                }

                written.Add(segment!);
            }
        }

        // Each block's segments, round after round, as the phone sends a WOD.
        List<WodSegmentDto> segments = [];
        int at = 0;
        foreach (BlockDraft block in Blocks)
        {
            List<WodSegmentDto> round = written.GetRange(at, block.Segments.Count);
            at += block.Segments.Count;
            for (int lap = 0; lap < block.Rounds; lap++)
            {
                segments.AddRange(round);
            }
        }

        DateTimeOffset? opens = AllDay ? null : new DateTimeOffset(OpensAt);
        DateTimeOffset? closes = AllDay ? null : new DateTimeOffset(ClosesAt);
        if (opens is not null && closes <= opens)
        {
            problem = WebTexts.DraftCloseAfterOpen;
            return false;
        }

        request = new WodRequest(
            Day,
            Title.Trim(),
            string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
            Scoring,
            Scoring == ResultScorings.Amrap || (Scoring == ResultScorings.ForTime && TransitionsIncluded),
            cap,
            segments,
            opens,
            closes,
            Kind,
            Attempts,
            HideRanking);
        return true;
    }
}

/// <summary>A block of the workout: its segments, done so many rounds (1 to 100, as in the phone's editor).</summary>
public sealed class BlockDraft
{
    public const int LeastRounds = 1;
    public const int MostRounds = 100;

    public List<SegmentDraft> Segments { get; } = [];

    public int Rounds { get; set; } = 1;

    public BlockDraft Copy()
    {
        BlockDraft copy = new() { Rounds = Rounds };
        copy.Segments.AddRange(Segments.Select(segment => segment.Copy()));
        return copy;
    }
}

/// <summary>One segment being written: a machine, running, or a movement of the catalogue (or one not in it).</summary>
public sealed class SegmentDraft
{
    public const string MachineKind = "machine";
    public const string MovementKind = "movement";

    public const string GuideNone = "none";
    public const string GuidePace = "pace";
    public const string GuideBest2K = "best2k";
    public const string GuideWatts = "watts";
    public const string GuideFtp = "ftp";

    public string Kind { get; set; } = MachineKind;

    public string Machine { get; set; } = ResultMachines.Row;

    /// <summary>A movement code of the catalogue, or empty for one written by hand (<see cref="ActivityName"/>).</summary>
    public string Movement { get; set; } = Movements.Run;

    public string ActivityName { get; set; } = string.Empty;

    public string Target { get; set; } = ResultTargets.Meters;

    public string Value { get; set; } = "500";

    public string Rest { get; set; } = string.Empty;

    public string StrokeRate { get; set; } = string.Empty;

    public string StrokeRateCap { get; set; } = string.Empty;

    /// <summary>none, pace (fixed), best2k, watts or ftp.</summary>
    public string Guide { get; set; } = GuideNone;

    public string GuideValue { get; set; } = string.Empty;

    public string GuideMargin { get; set; } = string.Empty;

    public string Note { get; set; } = string.Empty;

    public string Load { get; set; } = string.Empty;

    public bool IsMachine => Kind == MachineKind;

    public Movement? CatalogueMovement => IsMachine ? null : Movements.Find(Movement);

    /// <summary>What this segment can be measured in: a machine by meters, time or calories; a movement by its own measure.</summary>
    public IReadOnlyList<string> Targets => IsMachine
        ? [ResultTargets.Meters, ResultTargets.Time, ResultTargets.Calories]
        : CatalogueMovement is Movement movement
            ? [MeasureOf(movement.Measure)]
            : [ResultTargets.Repetitions, ResultTargets.Meters, ResultTargets.Time, ResultTargets.Calories];

    public SegmentDraft Copy() => (SegmentDraft)MemberwiseClone();

    public static SegmentDraft From(WodSegmentDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);
        SegmentDraft draft = new()
        {
            Kind = dto.Machine is null ? MovementKind : MachineKind,
            Machine = dto.Machine ?? ResultMachines.Row,
            Movement = dto.Movement ?? string.Empty,
            ActivityName = dto.Movement is null ? dto.Activity ?? string.Empty : string.Empty,
            Target = dto.Target,
            Value = dto.Target == ResultTargets.Time ? Format.Time(dto.TargetValue) : dto.TargetValue.ToString(CultureInfo.InvariantCulture),
            Rest = dto.RestAfterMs is int rest ? Format.Time(rest) : string.Empty,
            StrokeRate = dto.TargetStrokeRate?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            StrokeRateCap = dto.StrokeRateCap?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            Note = dto.Note ?? string.Empty,
            Load = dto.LoadKg?.ToString(CultureInfo.CurrentCulture) ?? string.Empty,
        };
        if (dto.PaceKind is string pace && dto.PaceMs is int paceMs)
        {
            draft.Guide = pace == PaceKinds.Fixed ? GuidePace : GuideBest2K;
            draft.GuideValue = pace == PaceKinds.Fixed ? Format.Pace(paceMs) : (paceMs / 1000).ToString("+0;-0;0", CultureInfo.InvariantCulture);
            draft.GuideMargin = dto.PaceMarginMs is int margin ? (margin / 1000).ToString(CultureInfo.InvariantCulture) : "2";
        }
        else if (dto.PowerKind is string power && dto.PowerValue is int value)
        {
            draft.Guide = power == PowerKinds.Watts ? GuideWatts : GuideFtp;
            draft.GuideValue = value.ToString(CultureInfo.InvariantCulture);
            draft.GuideMargin = (dto.PowerMarginPercent ?? 5).ToString(CultureInfo.InvariantCulture);
        }

        return draft;
    }

    public bool TryBuild(out WodSegmentDto? segment, out string? problem)
    {
        segment = null;
        problem = null;
        if (!Targets.Contains(Target))
        {
            Target = Targets[0];
        }

        int value;
        if (Target == ResultTargets.Time)
        {
            if (!Format.TryReadTime(Value, out value))
            {
                problem = WebTexts.DraftSegmentTime;
                return false;
            }
        }
        else if (!int.TryParse(Value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value) || value <= 0)
        {
            problem = WebTexts.DraftSegmentNumber;
            return false;
        }

        int? rest = null;
        if (Rest.Trim().Length > 0)
        {
            if (!Format.TryReadTime(Rest, out int read))
            {
                problem = WebTexts.DraftSegmentRest;
                return false;
            }

            rest = read;
        }

        if (!TryNumber(StrokeRate, out int? rate) || !TryNumber(StrokeRateCap, out int? cap))
        {
            problem = WebTexts.DraftSegmentRates;
            return false;
        }

        double? load = null;
        if (!IsMachine && Load.Trim().Length > 0)
        {
            if (!double.TryParse(Load.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double kilos) || kilos <= 0)
            {
                problem = WebTexts.DraftSegmentLoad;
                return false;
            }

            load = kilos;
        }

        string? activity = null;
        string? movement = null;
        if (!IsMachine)
        {
            if (CatalogueMovement is Movement known)
            {
                activity = known.Name;
                movement = known.Code;
            }
            else if (string.IsNullOrWhiteSpace(ActivityName))
            {
                problem = WebTexts.DraftSegmentMovement;
                return false;
            }
            else
            {
                activity = ActivityName.Trim();
            }
        }

        string? paceKind = null, powerKind = null;
        int? paceMs = null, paceMargin = null, powerValue = null, powerMargin = null;
        if (IsMachine && Guide != GuideNone)
        {
            if (!TryGuide(out paceKind, out paceMs, out paceMargin, out powerKind, out powerValue, out powerMargin, out problem))
            {
                return false;
            }
        }

        segment = new WodSegmentDto(
            IsMachine ? Machine : null,
            activity,
            Target,
            value,
            rest,
            IsMachine ? rate : null,
            string.IsNullOrWhiteSpace(Note) ? null : Note.Trim(),
            movement,
            load,
            IsMachine ? cap : null,
            paceKind,
            paceMs,
            paceMargin,
            powerKind,
            powerValue,
            powerMargin);
        return true;
    }

    private bool TryGuide(out string? paceKind, out int? paceMs, out int? paceMargin, out string? powerKind, out int? powerValue, out int? powerMargin, out string? problem)
    {
        paceKind = powerKind = null;
        paceMs = paceMargin = powerValue = powerMargin = null;
        problem = null;
        bool hasMargin = int.TryParse(GuideMargin.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int margin);
        switch (Guide)
        {
            case GuidePace:
                if (!Format.TryReadTime(GuideValue, out int pace))
                {
                    problem = WebTexts.DraftSegmentPace;
                    return false;
                }

                (paceKind, paceMs, paceMargin) = (PaceKinds.Fixed, pace, (hasMargin ? margin : 2) * 1000);
                return true;
            case GuideBest2K:
                if (!int.TryParse(GuideValue.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int offset))
                {
                    problem = WebTexts.DraftSegmentBest2k;
                    return false;
                }

                (paceKind, paceMs, paceMargin) = (PaceKinds.FromBest2K, offset * 1000, (hasMargin ? margin : 2) * 1000);
                return true;
            case GuideWatts:
            case GuideFtp:
                if (!int.TryParse(GuideValue.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int amount))
                {
                    problem = Guide == GuideWatts ? WebTexts.DraftSegmentWatts : WebTexts.DraftSegmentFtp;
                    return false;
                }

                (powerKind, powerValue, powerMargin) = (Guide == GuideWatts ? PowerKinds.Watts : PowerKinds.FromFtp, amount, hasMargin ? margin : 5);
                return true;
            default:
                return true;
        }
    }

    private static bool TryNumber(string text, out int? number)
    {
        number = null;
        if (text.Trim().Length == 0)
        {
            return true;
        }

        if (!int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int read))
        {
            return false;
        }

        number = read;
        return true;
    }

    private static string MeasureOf(MovementMeasure measure) => measure switch
    {
        MovementMeasure.Distance => ResultTargets.Meters,
        MovementMeasure.Time => ResultTargets.Time,
        MovementMeasure.Calories => ResultTargets.Calories,
        _ => ResultTargets.Repetitions,
    };
}
