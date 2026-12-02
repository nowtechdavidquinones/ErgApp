namespace ErgApp.Server.Domain.Results;

/// <summary>
/// A workout someone did, as the app recorded it. The server checks it is possible (ordered segments, values a person
/// can reach on a Concept2) and works out its totals and score itself, so the ranking never trusts a total the app
/// sends. A result typed in by hand and shared with a box waits for a coach before it counts there.
/// </summary>
public sealed class WorkoutResult
{
    public const int MaximumNameLength = 80;
    public const int MaximumSegments = 200;
    public const int MaximumNoteLength = 200;

    private static readonly TimeSpan s_longestSegment = TimeSpan.FromHours(10);
    private static readonly TimeSpan s_longestWorkout = TimeSpan.FromHours(24);
    private static readonly TimeSpan s_clockSkew = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan s_oldest = TimeSpan.FromDays(400);

    private readonly List<ResultSegment> _segments = [];
    private readonly List<ResultTrace> _traces = [];

    private WorkoutResult()
    {
        Name = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    /// <summary>The box it counts for, if it is shared with one.</summary>
    public Guid? BoxId { get; private set; }

    /// <summary>The box's WOD it was done for, if any; it follows that WOD's plan.</summary>
    public Guid? WodId { get; private set; }

    /// <summary>The contest between friends it was done for, if any; it follows that contest's workout.</summary>
    public Guid? ContestId { get; private set; }

    /// <summary>Done scaled (as the coach's notes say), not as prescribed: it ranks after every Rx result.</summary>
    public bool IsScaled { get; private set; }

    /// <summary>Its athlete keeps it out of every ranking; it stays theirs and in their history.</summary>
    public bool IsHidden { get; private set; }

    public string Name { get; private set; }

    public ResultOrigin Origin { get; private set; }

    public ResultScoring Scoring { get; private set; }

    /// <summary>Changes of machine count in the total time.</summary>
    public bool TransitionsIncluded { get; private set; }

    /// <summary>Segments in the plan (one round of an AMRAP).</summary>
    public int PlannedSegments { get; private set; }

    public bool IsInterrupted { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset FinishedAt { get; private set; }

    public DateTimeOffset UploadedAt { get; private set; }

    public bool IsFinished { get; private set; }

    /// <summary>The time that scores: with or without the changes of machine, as planned.</summary>
    public TimeSpan TotalTime { get; private set; }

    public TimeSpan ActiveTime { get; private set; }

    public int TotalMeters { get; private set; }

    public int TotalCalories { get; private set; }

    public int CompletedSegments { get; private set; }

    /// <summary>Meters, or calories for a calorie target, done in the segment the workout ended in.</summary>
    public int PartialWork { get; private set; }

    public ResultReview Review { get; private set; }

    public Guid? ReviewedBy { get; private set; }

    public DateTimeOffset? ReviewedAt { get; private set; }

    public string? ReviewNote { get; private set; }

    public bool HasPhoto { get; private set; }

    /// <summary>What looked wrong when it was sent (<see cref="ResultIntegrity"/>), comma-separated; empty when nothing did.</summary>
    public string? Suspicions { get; private set; }

    /// <summary>Signed by the key of the phone that signed in, so it came from that app and nobody changed it on the way.</summary>
    public bool IsSigned { get; private set; }

    /// <summary>What the phone recorded inside each segment on a machine; loaded only when asked for.</summary>
    public IReadOnlyList<ResultTrace> Traces => _traces;

    /// <summary>Flagged and not looked at yet by one of its box's coaches.</summary>
    public bool NeedsCoachLook => Suspicions is not null && ReviewedAt is null && Review != ResultReview.Disqualified && ArchivedAt is null;

    /// <summary>
    /// A segment went above the stroke rate cap of the WOD or contest it was done for: it stays out of that ranking,
    /// but it still adds to the box's accumulated challenges (the meters were rowed).
    /// </summary>
    public bool BrokeRateCap { get; private set; }

    /// <summary>
    /// A coach took it out of everything in the box (it is not edited: the athlete types in the right one by hand), and
    /// can put it back.
    /// </summary>
    public DateTimeOffset? ArchivedAt { get; private set; }

    public Guid? ArchivedBy { get; private set; }

    public bool IsArchived => ArchivedAt is not null;

    /// <summary>Whose it was before a coach gave it to the athlete who actually did it (a shared phone in class).</summary>
    public Guid? TransferredFrom { get; private set; }

    public Guid? TransferredBy { get; private set; }

    public DateTimeOffset? TransferredAt { get; private set; }

    public IReadOnlyList<ResultSegment> Segments => _segments;

    /// <summary>Counts in its box: read from the monitor, or typed in by hand and approved by a coach.</summary>
    public bool CountsInBox => BoxId is not null && ArchivedAt is null && Review is ResultReview.NotNeeded or ResultReview.Approved;

    /// <summary>What is wrong with a result, as short codes the app can show; empty when it can be recorded.</summary>
    public static IReadOnlyList<string> Problems(ResultInput input, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(input);
        List<string> problems = [];
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Trim().Length > MaximumNameLength)
        {
            problems.Add("name");
        }

        if (!Enum.IsDefined(input.Origin) || !Enum.IsDefined(input.Scoring))
        {
            problems.Add("kind");
        }

        IReadOnlyList<SegmentInput> segments = input.Segments ?? [];
        if (segments.Count is 0 or > MaximumSegments || segments.Any(segment => segment is null))
        {
            problems.Add("segment_count");
            return problems;
        }

        if (input.Scoring != ResultScoring.Free && (input.PlannedSegments < 1 || input.PlannedSegments > MaximumSegments
            || (input.Scoring != ResultScoring.Amrap && segments.Count > input.PlannedSegments)))
        {
            problems.Add("planned_segments");
        }

        if (input.StartedAt > segments[0].StartedAt || input.StartedAt < now - s_oldest || segments[^1].StartedAt + segments[^1].Elapsed > now + s_clockSkew)
        {
            problems.Add("dates");
        }

        for (int index = 0; index < segments.Count; index++)
        {
            SegmentInput segment = segments[index];
            if (index > 0 && segment.StartedAt < segments[index - 1].StartedAt + segments[index - 1].Elapsed)
            {
                problems.Add("segment_order");
            }

            if (segment.IsPartial && index < segments.Count - 1)
            {
                problems.Add("partial_not_last");
            }

            problems.AddRange(SegmentProblems(segment));
        }

        if (segments[^1].StartedAt + segments[^1].Elapsed - input.StartedAt > s_longestWorkout)
        {
            problems.Add("too_long");
        }

        return [.. problems.Distinct()];
    }

    public static WorkoutResult Record(Guid id, Guid userId, Guid? boxId, ResultInput input, DateTimeOffset now, Guid? wodId = null, Guid? contestId = null, ResultSigning signing = ResultSigning.None, bool brokeRateCap = false)
    {
        IReadOnlyList<string> problems = Problems(input, now);
        if (id == Guid.Empty || problems.Count > 0)
        {
            throw new ArgumentException($"The result cannot be recorded: {string.Join(", ", problems)}.", nameof(input));
        }

        WorkoutResult result = new()
        {
            Id = id,
            UserId = userId,
            BoxId = boxId,
            WodId = boxId is null ? null : wodId,
            ContestId = contestId,
            IsScaled = input.IsScaled,
            IsHidden = input.IsHidden,
            Name = input.Name!.Trim(),
            Origin = input.Origin,
            Scoring = input.Scoring,
            TransitionsIncluded = input.TransitionsIncluded,
            PlannedSegments = input.Scoring == ResultScoring.Free ? input.Segments.Count : input.PlannedSegments,
            IsInterrupted = input.IsInterrupted,
            StartedAt = input.StartedAt.ToUniversalTime(),
            UploadedAt = now,
        };
        for (int index = 0; index < input.Segments.Count; index++)
        {
            SegmentInput segment = input.Segments[index];
            result._segments.Add(ResultSegment.From(id, index + 1, segment));
            if (segment is { Machine: not null, Trace: { Samples: not null } trace } && trace.Encoded.Length <= ResultTrace.MaximumLength)
            {
                result._traces.Add(ResultTrace.Of(id, index + 1, trace.Encoded));
            }
        }

        result.Score();
        result.Review = result.ReviewFor(boxId);
        result.IsSigned = signing == ResultSigning.Valid;
        result.BrokeRateCap = brokeRateCap && (wodId is not null || contestId is not null);
        IEnumerable<string> suspicions = ResultIntegrity.SuspicionsOf(input).Concat(signing switch
        {
            ResultSigning.Missing => [ResultIntegrity.NotSigned],
            ResultSigning.Invalid => [ResultIntegrity.BadSignature],
            _ => [],
        });
        string joined = string.Join(',', suspicions.Distinct().Order(StringComparer.Ordinal));
        result.Suspicions = joined.Length == 0 ? null : joined.Length > ResultIntegrity.MaximumLength ? joined[..ResultIntegrity.MaximumLength] : joined;
        return result;
    }

    /// <summary>
    /// Shares it with a box, or stops sharing it; a result typed in by hand goes back to waiting for a coach, and it no
    /// longer counts for the WOD of the box it leaves.
    /// </summary>
    public void ShareWith(Guid? boxId)
    {
        if (boxId != BoxId)
        {
            WodId = null;
        }

        BoxId = boxId;
        Review = ReviewFor(boxId);
        ReviewedBy = null;
        ReviewedAt = null;
        ReviewNote = null;
    }

    /// <summary>A coach approves or rejects a result typed in by hand. False when it is not waiting for that.</summary>
    public bool Decide(bool approve, Guid coachId, string? note, DateTimeOffset now)
    {
        if (Review != ResultReview.Pending || coachId == UserId)
        {
            return false;
        }

        string? cleaned = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (cleaned?.Length > MaximumNoteLength)
        {
            return false;
        }

        Review = approve ? ResultReview.Approved : ResultReview.Rejected;
        ReviewedBy = coachId;
        ReviewedAt = now;
        ReviewNote = cleaned;
        return true;
    }

    /// <summary>
    /// One of its box's coaches takes it out of the rankings because it looks wrong, or puts it back. Never their own,
    /// and only a result that counts (or counted) in the box. False when that does not apply.
    /// </summary>
    public bool Judge(bool valid, Guid coachId, string? note, DateTimeOffset now)
    {
        string? cleaned = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (coachId == UserId || BoxId is null || cleaned?.Length > MaximumNoteLength
            || Review is not (ResultReview.NotNeeded or ResultReview.Approved or ResultReview.Disqualified))
        {
            return false;
        }

        if (valid && Review == ResultReview.Disqualified)
        {
            Review = Origin == ResultOrigin.Manual ? ResultReview.Approved : ResultReview.NotNeeded;
        }
        else if (!valid)
        {
            Review = ResultReview.Disqualified;
        }

        ReviewedBy = coachId;
        ReviewedAt = now;
        ReviewNote = cleaned ?? (valid ? null : ReviewNote);
        return true;
    }

    /// <summary>A coach of its box takes it out of everything in the box, or puts it back. Never their own; false when nothing changes.</summary>
    public bool Archive(bool archived, Guid coachId, DateTimeOffset now)
    {
        if (coachId == UserId || BoxId is null || archived == IsArchived)
        {
            return false;
        }

        ArchivedAt = archived ? now : null;
        ArchivedBy = archived ? coachId : null;
        return true;
    }

    /// <summary>
    /// A coach of its box gives it to the athlete who actually did it (it was recorded on someone else's phone).
    /// Never their own, never to its current owner, and never one done for a contest between friends (its members
    /// are not the box's). False when that does not apply.
    /// </summary>
    public bool TransferTo(Guid athleteId, Guid coachId, DateTimeOffset now)
    {
        if (athleteId == Guid.Empty || athleteId == UserId || coachId == UserId || BoxId is null || ContestId is not null)
        {
            return false;
        }

        TransferredFrom = UserId;
        TransferredBy = coachId;
        TransferredAt = now;
        UserId = athleteId;
        return true;
    }

    public void PhotoAdded() => HasPhoto = true;

    /// <summary>Its photo was deleted once a coach decided on it: it was only there for that decision.</summary>
    public void PhotoRemoved() => HasPhoto = false;

    /// <summary>A coach has already approved or rejected it: its photo is no longer asked for.</summary>
    public bool IsDecided => Review is ResultReview.Approved or ResultReview.Rejected && ReviewedAt is not null;

    /// <summary>Its athlete hides it from the rankings, or shows it again.</summary>
    public void Hide(bool hidden) => IsHidden = hidden;

    /// <summary>The WOD it was done for has been removed: it stays in the box, just not for a WOD.</summary>
    public void LeaveWod() => WodId = null;

    /// <summary>The contest it was done for has been removed, or its athlete left it: it stays theirs, just not for a contest.</summary>
    public void LeaveContest() => ContestId = null;

    private ResultReview ReviewFor(Guid? boxId)
        => boxId is not null && Origin == ResultOrigin.Manual ? ResultReview.Pending : ResultReview.NotNeeded;

    private void Score()
    {
        ResultSegment last = _segments[^1];
        FinishedAt = last.FinishedAt;
        ActiveTime = _segments.Aggregate(TimeSpan.Zero, (total, segment) => total + segment.Elapsed);
        TotalTime = TransitionsIncluded ? FinishedAt - StartedAt : ActiveTime;
        TotalMeters = _segments.Sum(segment => segment.Meters);
        TotalCalories = _segments.Sum(segment => segment.Calories);
        CompletedSegments = _segments.Count(segment => !segment.IsPartial);
        PartialWork = !last.IsPartial ? 0 : last.TargetKind switch
        {
            SegmentTargetKind.Calories => last.Calories,
            SegmentTargetKind.Repetitions => last.Repetitions ?? 0,
            _ => last.Meters,
        };
        IsFinished = Scoring switch
        {
            ResultScoring.Free => !IsInterrupted,
            ResultScoring.Amrap => false,
            _ => !IsInterrupted && !last.IsPartial && _segments.Count == PlannedSegments,
        };
    }

    private static IEnumerable<string> SegmentProblems(SegmentInput segment)
    {
        if (segment.Elapsed <= TimeSpan.Zero || segment.Elapsed > s_longestSegment)
        {
            yield return "segment_time";
        }

        if (!Enum.IsDefined(segment.TargetKind) || segment.TargetValue < 0 || segment.TargetValue > (segment.TargetKind switch
        {
            SegmentTargetKind.Meters => 100_000,
            SegmentTargetKind.Time => 36_000_000,
            SegmentTargetKind.Calories => 9_999,
            SegmentTargetKind.Repetitions => 9_999,
            _ => 0,
        }) || (segment.TargetKind == SegmentTargetKind.Repetitions && segment.Machine is not null))
        {
            yield return "segment_target";
        }

        if (segment.Machine is not ErgMachine machine)
        {
            if (string.IsNullOrWhiteSpace(segment.Activity) || segment.Activity.Trim().Length > ResultSegment.MaximumActivityLength
                || segment.Meters != 0 || segment.Calories != 0 || segment.AverageStrokeRate != 0 || segment.AverageWatts != 0
                || segment.StrokeCount is not null || segment.DragFactor is not null || segment.MaximumWatts is not null
                || !Movements.IsCode(segment.Movement) || segment.LoadKilograms is <= 0 or > Movements.MaximumLoadKilograms
                || segment.Repetitions is < 0 or > 9_999 || (segment.Repetitions is not null && segment.TargetKind != SegmentTargetKind.Repetitions))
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

        int highestRate = machine switch { ErgMachine.Bike => 200, ErgMachine.Ski => 120, _ => 80 };
        if (segment.Meters is < 0 or > 100_000 || segment.Calories is < 0 or > 9_999 || segment.AverageStrokeRate < 0 || segment.AverageStrokeRate > highestRate
            || segment.AverageWatts is < 0 or > 3_000 || segment.MaximumWatts is < 0 or > 4_000 || segment.StrokeCount is < 0 or > 100_000
            || segment.DragFactor is < 1 or > 400 || segment.AverageHeartRate is < 30 or > 250 || segment.MaximumHeartRate is < 30 or > 250
            || segment.Movement is not null || segment.LoadKilograms is not null || segment.Repetitions is not null)
        {
            yield return "segment_values";
        }

        // Faster than anybody has gone: 0:55 per 500 m on the rower or the ski, 0:35 per 1000 m on the bike.
        if (segment.Meters >= 100)
        {
            double secondsPerReference = segment.Elapsed.TotalSeconds / segment.Meters * (machine == ErgMachine.Bike ? 1000 : 500);
            if (secondsPerReference < (machine == ErgMachine.Bike ? 35 : 55))
            {
                yield return "impossible_pace";
            }
        }
    }
}

/// <summary>A result as the app sends it, before it is checked.</summary>
public sealed record ResultInput(
    string? Name,
    ResultOrigin Origin,
    ResultScoring Scoring,
    bool TransitionsIncluded,
    int PlannedSegments,
    bool IsInterrupted,
    DateTimeOffset StartedAt,
    IReadOnlyList<SegmentInput> Segments,
    bool IsScaled = false,
    bool IsHidden = false);
