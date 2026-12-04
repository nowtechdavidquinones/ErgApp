using ErgApp.Server.Domain.Athletes;
using ErgApp.Server.Domain.Results;
using ErgApp.Server.Domain.Wods;

namespace ErgApp.Server.Application.Live;

/// <summary>
/// A live session of a box's WOD, kept only in the server's memory: who is in it, their last numbers and where the
/// current start is. Nothing in it decides a ranking. Every method expects the caller to hold <see cref="Gate"/>,
/// which <see cref="LiveSessions"/> does.
/// </summary>
public sealed class LiveSession
{
    private readonly Dictionary<Guid, LiveParticipant> _participants = [];
    private readonly List<HeatResult> _results = [];
    private long _nextOrder;

    private LiveSession(Guid boxId, LiveWod wod, LiveMode mode, int lanes, Guid openedBy, DateTimeOffset now)
    {
        Id = Guid.NewGuid();
        BoxId = boxId;
        Wod = wod;
        Mode = mode;
        Lanes = lanes;
        OpenedBy = openedBy;
        OpenedAt = now;
    }

    internal Lock Gate { get; } = new();

    public Guid Id { get; }

    public Guid BoxId { get; }

    public LiveWod Wod { get; }

    public LiveMode Mode { get; }

    /// <summary>Lanes per start: up to 12 by heats, the 24 places of a class together, unlimited room when free.</summary>
    public int Lanes { get; }

    public Guid OpenedBy { get; }

    public DateTimeOffset OpenedAt { get; }

    public LivePhase Phase { get; private set; }

    public DateTimeOffset? StartsAt { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>The start being prepared, raced or just ended; always 1 outside a session by heats.</summary>
    public int CurrentHeat { get; private set; } = 1;

    public int HeatCount => Math.Max(CurrentHeat, _participants.Count == 0 ? 1 : _participants.Values.Max(participant => participant.Heat));

    public bool IsClosed => Phase == LivePhase.Closed;

    internal BoardCache? Board { get; set; }

    public static IReadOnlyList<string> Problems(LiveMode mode, int lanes)
    {
        List<string> problems = [];
        if (!Enum.IsDefined(mode))
        {
            problems.Add("mode");
        }

        if (mode == LiveMode.Heats && lanes is < 1 or > LiveRules.MaximumLanes)
        {
            problems.Add("lanes");
        }

        return problems;
    }

    public static LiveSession Open(Wod wod, LiveMode mode, int lanes, Guid openedBy, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(wod);
        if (Problems(mode, lanes).Count > 0)
        {
            throw new ArgumentException("The live session cannot be opened like that.");
        }

        LiveWod kept = new(
            wod.Id,
            wod.Title,
            wod.Scoring,
            wod.Segments.Count,
            wod.ClosesAt,
            [.. wod.Segments.Where(segment => segment.Machine is not null).Select(segment => segment.Machine!.Value).Distinct().Order()],
            [.. wod.Segments.OrderBy(segment => segment.Position).Select(LivePiece.Of)]);
        int room = mode switch
        {
            LiveMode.Heats => lanes,
            LiveMode.Together => LiveRules.MaximumTogether,
            _ => LiveRules.MaximumFree,
        };
        return new LiveSession(wod.BoxId, kept, mode, room, openedBy, now);
    }

    public IReadOnlyCollection<LiveParticipant> Participants => _participants.Values;

    public IReadOnlyList<HeatResult> Results => _results;

    public LiveParticipant? Find(Guid userId) => _participants.GetValueOrDefault(userId);

    /// <summary>
    /// Moves time on: the countdown ends in the race, and the session closes when its WOD does (results can no longer
    /// count) or when it has been open too long.
    /// </summary>
    public void Advance(DateTimeOffset now)
    {
        if (IsClosed)
        {
            return;
        }

        if (now >= Wod.ClosesAt || now >= OpenedAt + LiveRules.LongestOpen)
        {
            Close(now);
            return;
        }

        if (Phase == LivePhase.Countdown && now >= StartsAt)
        {
            Phase = LivePhase.Racing;
        }
    }

    public LiveProblem Join(Guid userId, string name, Sex? sex, string? ageBand, DateTimeOffset now)
    {
        if (IsClosed)
        {
            return LiveProblem.Closed;
        }

        if (_participants.ContainsKey(userId))
        {
            return LiveProblem.None;
        }

        if (Mode == LiveMode.Free)
        {
            ForgetSilent(now);
        }

        int heat = 1;
        if (Mode == LiveMode.Heats)
        {
            heat = FirstOpenHeat;
            while (InHeat(heat).Count >= Lanes)
            {
                heat++;
            }

            if (heat > LiveRules.MaximumHeats)
            {
                return LiveProblem.Full;
            }
        }
        else if (_participants.Count >= Lanes)
        {
            return LiveProblem.Full;
        }

        _participants[userId] = new LiveParticipant(userId, name, sex, ageBand, now, _nextOrder++) { Heat = heat };
        return LiveProblem.None;
    }

    public bool Leave(Guid userId) => _participants.Remove(userId);

    public LiveProblem SetReady(Guid userId, bool ready)
    {
        if (IsClosed)
        {
            return LiveProblem.Closed;
        }

        if (!_participants.TryGetValue(userId, out LiveParticipant? participant))
        {
            return LiveProblem.NotJoined;
        }

        participant.Ready = ready;
        return LiveProblem.None;
    }

    /// <summary>
    /// Takes an athlete's sample. Outside their start, or before the coach starts it, it is ignored; during the
    /// countdown, having rowed is a false start; when the last of the start finishes, the start ends.
    /// </summary>
    public LiveProblem Record(Guid userId, LiveSample sample, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(sample);
        if (IsClosed)
        {
            return LiveProblem.Closed;
        }

        if (!_participants.TryGetValue(userId, out LiveParticipant? participant))
        {
            return LiveProblem.NotJoined;
        }

        if (Mode == LiveMode.Free)
        {
            Take(participant, sample, now);
            return LiveProblem.None;
        }

        if (participant.Heat != CurrentHeat)
        {
            return LiveProblem.None;
        }

        if (Phase == LivePhase.Countdown)
        {
            if (sample.Started || sample.Meters > 0 || sample.Calories > 0)
            {
                participant.FalseStart = true;
            }

            participant.LastSeenAt = now;
            return LiveProblem.None;
        }

        if (Phase != LivePhase.Racing)
        {
            participant.LastSeenAt = now;
            return LiveProblem.None;
        }

        Take(participant, sample, now);
        if (InHeat(CurrentHeat).All(racer => racer.FinishedAt is not null))
        {
            EndHeat();
        }

        return LiveProblem.None;
    }

    /// <summary>«Prepare»: the phones of the start program their monitor; pressed again during a start, it starts over.</summary>
    public LiveProblem Prepare()
    {
        if (IsClosed)
        {
            return LiveProblem.Closed;
        }

        if (Mode == LiveMode.Free || (Mode == LiveMode.Heats && Phase == LivePhase.HeatDone))
        {
            return LiveProblem.WrongPhase;
        }

        foreach (LiveParticipant participant in InHeat(CurrentHeat))
        {
            participant.ResetRace();
        }

        Phase = LivePhase.Preparing;
        StartsAt = null;
        return LiveProblem.None;
    }

    /// <summary>The start: ten seconds on the server's clock, the same on the screen and on every phone.</summary>
    public LiveProblem Start(DateTimeOffset now)
    {
        if (IsClosed)
        {
            return LiveProblem.Closed;
        }

        if (Mode == LiveMode.Free || Phase is not (LivePhase.Waiting or LivePhase.Preparing) || InHeat(CurrentHeat).Count == 0)
        {
            return LiveProblem.WrongPhase;
        }

        if (Phase == LivePhase.Waiting)
        {
            foreach (LiveParticipant participant in InHeat(CurrentHeat))
            {
                participant.ResetRace();
            }
        }

        StartsAt = now + LiveRules.Countdown;
        Phase = LivePhase.Countdown;
        return LiveProblem.None;
    }

    /// <summary>Ends the start now, when someone will not finish (no signal, gave up): they are left without a place.</summary>
    public LiveProblem FinishHeat()
    {
        if (IsClosed)
        {
            return LiveProblem.Closed;
        }

        if (Phase is not (LivePhase.Countdown or LivePhase.Racing))
        {
            return LiveProblem.WrongPhase;
        }

        EndHeat();
        return LiveProblem.None;
    }

    /// <summary>On to the next start, also to skip one that will not be raced.</summary>
    public LiveProblem NextHeat()
    {
        if (IsClosed)
        {
            return LiveProblem.Closed;
        }

        if (Mode != LiveMode.Heats || Phase is LivePhase.Countdown or LivePhase.Racing || CurrentHeat >= HeatCount)
        {
            return LiveProblem.WrongPhase;
        }

        CurrentHeat++;
        Phase = LivePhase.Waiting;
        StartsAt = null;
        return LiveProblem.None;
    }

    public void Close(DateTimeOffset now)
    {
        if (IsClosed)
        {
            return;
        }

        if (Phase is LivePhase.Countdown or LivePhase.Racing)
        {
            EndHeat();
        }

        Phase = LivePhase.Closed;
        StartsAt = null;
        ClosedAt = now;
    }

    /// <summary>
    /// The coach moves people between the starts still to come, in lane order. Nobody of a start that ended or is
    /// being raced moves, and no start goes over its lanes.
    /// </summary>
    public LiveProblem AssignHeats(IReadOnlyList<(Guid UserId, int Heat)> assignments)
    {
        ArgumentNullException.ThrowIfNull(assignments);
        if (IsClosed)
        {
            return LiveProblem.Closed;
        }

        if (Mode != LiveMode.Heats)
        {
            return LiveProblem.WrongPhase;
        }

        int first = FirstOpenHeat;
        if (assignments.Count == 0
            || assignments.Select(assignment => assignment.UserId).Distinct().Count() != assignments.Count
            || assignments.Any(assignment => assignment.Heat < first || assignment.Heat > LiveRules.MaximumHeats
                || !_participants.TryGetValue(assignment.UserId, out LiveParticipant? participant) || participant.Heat < first))
        {
            return LiveProblem.InvalidHeats;
        }

        Dictionary<Guid, int> moved = assignments.ToDictionary(assignment => assignment.UserId, assignment => assignment.Heat);
        bool overfull = _participants.Values
            .GroupBy(participant => moved.GetValueOrDefault(participant.UserId, participant.Heat))
            .Any(heat => heat.Count() > Lanes);
        if (overfull)
        {
            return LiveProblem.InvalidHeats;
        }

        foreach ((Guid userId, int heat) in assignments)
        {
            LiveParticipant participant = _participants[userId];
            participant.Heat = heat;
            participant.Order = _nextOrder++;
        }

        return LiveProblem.None;
    }

    /// <summary>
    /// Shares out everybody not raced yet among the starts to come: in the order they joined, or by category (sex and
    /// age group), a category never sharing a start with another.
    /// </summary>
    public LiveProblem AutoHeats(bool byCategory)
    {
        if (IsClosed)
        {
            return LiveProblem.Closed;
        }

        if (Mode != LiveMode.Heats)
        {
            return LiveProblem.WrongPhase;
        }

        int first = FirstOpenHeat;
        List<LiveParticipant> waiting = [.. _participants.Values.Where(participant => participant.Heat >= first).OrderBy(participant => participant.JoinedAt).ThenBy(participant => participant.Order)];
        IEnumerable<IEnumerable<LiveParticipant>> groups = byCategory
            ? waiting.GroupBy(participant => (participant.Sex, participant.AgeBand))
                .OrderBy(group => group.Key.Sex is null ? 2 : (int)group.Key.Sex.Value)
                .ThenBy(group => group.Key.AgeBand ?? "~", StringComparer.Ordinal)
                .Select(group => group.AsEnumerable())
            : [waiting];
        List<(LiveParticipant Participant, int Heat)> plan = [];
        int heat = first;
        foreach (IEnumerable<LiveParticipant> group in groups)
        {
            foreach (LiveParticipant[] chunk in group.Chunk(Lanes))
            {
                plan.AddRange(chunk.Select(participant => (participant, heat)));
                heat++;
            }
        }

        if (heat - 1 > LiveRules.MaximumHeats)
        {
            return LiveProblem.InvalidHeats;
        }

        foreach ((LiveParticipant participant, int assigned) in plan)
        {
            participant.Heat = assigned;
            participant.Order = _nextOrder++;
        }

        return LiveProblem.None;
    }

    /// <summary>Whether the athlete's start is the one being prepared or raced (always, in a free session).</summary>
    public bool IsTurnOf(LiveParticipant participant)
    {
        ArgumentNullException.ThrowIfNull(participant);
        return !IsClosed && (Mode == LiveMode.Free || (participant.Heat == CurrentHeat && Phase is LivePhase.Preparing or LivePhase.Countdown or LivePhase.Racing));
    }

    public LiveSessionView View(DateTimeOffset now)
    {
        List<LiveRow> rows = Mode == LiveMode.Free ? FreeRows(now) : RaceRows(now);
        List<LiveHeat> heats = [.. Enumerable.Range(1, HeatCount).Select(number => new LiveHeat(
            number,
            [.. InHeat(number).Select((participant, index) => EntryOf(participant, index + 1))],
            Mode == LiveMode.Heats ? _results.Any(result => result.Number == number) : Phase == LivePhase.HeatDone))];
        return new LiveSessionView(
            Id,
            BoxId,
            Wod,
            Mode,
            Lanes,
            Phase,
            ViewFor(rows),
            now,
            StartsAt,
            OpenedAt,
            ClosedAt,
            CurrentHeat,
            HeatCount,
            rows,
            Mode == LiveMode.Free ? [] : heats,
            _results.Count == 0 ? null : _results[^1],
            _participants.Count)
        {
            Inside = Mode == LiveMode.Free
                ? [.. _participants.Values.OrderBy(participant => participant.Order).Select(participant => EntryOf(participant, 0))]
                : [.. heats.SelectMany(heat => heat.Athletes)],
        };
    }

    /// <summary>The start new people join: the current one until it starts, the next one after.</summary>
    private int FirstOpenHeat => Phase is LivePhase.Waiting or LivePhase.Preparing ? CurrentHeat : CurrentHeat + 1;

    private List<LiveParticipant> InHeat(int heat)
        => [.. _participants.Values.Where(participant => participant.Heat == heat).OrderBy(participant => participant.Order)];

    private static void Take(LiveParticipant participant, LiveSample sample, DateTimeOffset now)
    {
        participant.Last = sample;
        participant.LastSeenAt = now;
        participant.FinishedAt = sample.Finished ? participant.FinishedAt ?? now : null;
    }

    private void ForgetSilent(DateTimeOffset now)
    {
        foreach (LiveParticipant participant in _participants.Values.Where(participant => (participant.LastSeenAt ?? participant.JoinedAt) < now - LiveRules.Forgotten).ToList())
        {
            _participants.Remove(participant.UserId);
        }
    }

    private void EndHeat()
    {
        List<LiveParticipant> racers = Ranked(InHeat(CurrentHeat));
        int number = Mode == LiveMode.Heats ? CurrentHeat : _results.Count + 1;
        _results.RemoveAll(result => Mode == LiveMode.Heats && result.Number == number);
        _results.Add(new HeatResult(number, [.. racers.Select((racer, index) => new HeatPlace(
            racer.FinishedAt is null ? 0 : index + 1,
            racer.UserId,
            racer.Name,
            racer.FinishedAt is not null,
            racer.FalseStart,
            racer.Last?.ElapsedMs ?? 0,
            racer.Last?.Meters ?? 0,
            racer.Last?.Calories ?? 0))]));
        Phase = LivePhase.HeatDone;
        StartsAt = null;
    }

    /// <summary>
    /// Best first, as in the live race: who finished before who did not (the fastest first when the WOD is for time,
    /// otherwise the most done), then the most of the plan done, the most meters and calories.
    /// </summary>
    private List<LiveParticipant> Ranked(IEnumerable<LiveParticipant> racers)
    {
        bool forTime = Wod.Scoring == ResultScoring.ForTime;
        return [.. racers
            .OrderBy(racer => racer.FinishedAt is null)
            .ThenBy(racer => forTime && racer.FinishedAt is not null ? racer.Last?.ElapsedMs ?? int.MaxValue : 0)
            .ThenByDescending(racer => racer.Last?.Progress ?? 0)
            .ThenByDescending(racer => racer.Last?.Meters ?? 0)
            .ThenByDescending(racer => racer.Last?.Calories ?? 0)
            .ThenBy(racer => racer.Order)];
    }

    private List<LiveRow> RaceRows(DateTimeOffset now)
    {
        List<LiveParticipant> heat = InHeat(CurrentHeat);
        Dictionary<Guid, int> lanes = heat.Select((participant, index) => (participant.UserId, Lane: index + 1)).ToDictionary(pair => pair.UserId, pair => pair.Lane);
        bool positioned = Phase is LivePhase.Racing or LivePhase.HeatDone or LivePhase.Closed;
        List<LiveParticipant> ranked = positioned ? Ranked(heat) : heat;
        LiveParticipant? leader = positioned ? ranked.FirstOrDefault() : null;
        return [.. ranked.Select((participant, index) => RowOf(
            participant,
            lanes[participant.UserId],
            positioned ? index + 1 : 0,
            now,
            leader is null || participant.FinishedAt is not null || ReferenceEquals(participant, leader) ? null : Math.Max(0, (leader.Last?.Meters ?? 0) - (participant.Last?.Meters ?? 0)),
            leader?.FinishedAt is not null && participant.FinishedAt is not null && !ReferenceEquals(participant, leader)
                ? (participant.Last?.ElapsedMs ?? 0) - (leader.Last?.ElapsedMs ?? 0)
                : null))];
    }

    /// <summary>Who is training now in a free session: a recent sample, or finished a moment ago.</summary>
    private List<LiveRow> FreeRows(DateTimeOffset now)
        => [.. _participants.Values
            .Where(participant => participant.LastSeenAt is DateTimeOffset seen
                && (participant.FinishedAt is DateTimeOffset finished ? now - finished <= LiveRules.FinishedShown : now - seen <= LiveRules.StillTraining))
            .OrderBy(participant => participant.FinishedAt is not null)
            .ThenBy(participant => participant.Order)
            .Select((participant, index) => RowOf(participant, index + 1, 0, now, null, null))];

    private static LiveEntry EntryOf(LiveParticipant participant, int lane)
        => new(participant.UserId, participant.Name, participant.Sex, participant.AgeBand, participant.Heat, lane, participant.Ready);

    private static LiveRow RowOf(LiveParticipant participant, int lane, int position, DateTimeOffset now, int? gapMeters, int? gapMs)
        => new(EntryOf(participant, lane), position, HasSignal(participant, now), participant.FinishedAt is not null, participant.FalseStart, participant.Last, gapMeters, gapMs);

    private static bool HasSignal(LiveParticipant participant, DateTimeOffset now)
        => participant.FinishedAt is not null || (participant.LastSeenAt is DateTimeOffset seen && now - seen <= LiveRules.SignalLost);

    private LiveView ViewFor(List<LiveRow> rows)
    {
        if (IsClosed)
        {
            return LiveView.Podium;
        }

        if (Mode == LiveMode.Free)
        {
            return rows.Count > LiveRules.MaximumLanes ? LiveView.Cards : LiveView.Day;
        }

        if (Phase == LivePhase.HeatDone)
        {
            return LiveView.Between;
        }

        return rows.Count > LiveRules.MaximumLanes ? LiveView.Cards : LiveView.Race;
    }
}

/// <summary>The WOD's ranking as last read, so a screen asking every second does not read it every second.</summary>
internal sealed record BoardCache(DateTimeOffset ReadAt, IReadOnlyList<LiveBoardRow> Rows, bool Hidden);
