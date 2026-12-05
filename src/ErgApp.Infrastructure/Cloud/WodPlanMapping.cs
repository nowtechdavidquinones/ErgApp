using ErgApp.Application.Cloud;
using ErgApp.Contracts.V1.Contests;
using ErgApp.Contracts.V1.Plans;
using ErgApp.Contracts.V1.Results;
using ErgApp.Contracts.V1.Wods;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.Infrastructure.Cloud;

/// <summary>
/// The coach's WOD as a plan the app runs and the monitors are programmed with. One block, one round, segments in the
/// coach's order, so the result follows the WOD segment by segment. A WOD this version of the app cannot run (something
/// it does not know) has no plan: it is shown, not started.
/// </summary>
internal static class WodPlanMapping
{
    public static CloudWod ToWod(WodResponse wod) => new(
        wod.Id,
        wod.BoxId,
        wod.Day,
        wod.Title,
        wod.Description,
        wod.Kind == WodKinds.Extra ? CloudWodKind.Extra : CloudWodKind.Daily,
        wod.Attempts == WodAttemptRules.First ? CloudWodAttempts.First : CloudWodAttempts.Best,
        wod.OpensAt,
        wod.ClosesAt,
        PlanOf(wod),
        wod.HideRanking);

    /// <summary>The coach's draft in the server's words: one round, segments in order.</summary>
    public static WodRequest ToRequest(WodDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        WorkoutPlan plan = draft.Plan;
        return new WodRequest(
            draft.Day,
            draft.Title,
            draft.Description,
            plan.Scoring switch
            {
                IntervalsScoring => ResultScorings.Intervals,
                AmrapScoring => ResultScorings.Amrap,
                _ => ResultScorings.ForTime,
            },
            plan.TransitionTiming == TransitionTiming.Included,
            plan.Scoring is AmrapScoring amrap && amrap.TimeCap is TimeSpan cap ? (int)cap.TotalMilliseconds : null,
            [.. plan.OneRound.Select(planned => ToSegment(planned.Segment))],
            draft.OpensAt,
            draft.ClosesAt,
            draft.Kind == CloudWodKind.Extra ? WodKinds.Extra : WodKinds.Daily,
            draft.Attempts == CloudWodAttempts.First ? WodAttemptRules.First : WodAttemptRules.Best,
            draft.HideRanking);
    }

    /// <summary>A contest's workout runs like a WOD's: one round, the creator's order.</summary>
    public static CloudContest ToContest(ContestResponse contest)
    {
        ArgumentNullException.ThrowIfNull(contest);
        WodResponse asWod = new(
            contest.Id, Guid.Empty, DateOnly.FromDateTime(contest.OpensAt.UtcDateTime), contest.Title, contest.Description, contest.Scoring, contest.TransitionsIncluded,
            contest.TimeCapMs, contest.Segments, contest.OpensAt, contest.ClosesAt, WodKinds.Daily, contest.Attempts);
        return new CloudContest(
            contest.Id,
            contest.Code,
            contest.Title,
            contest.Description,
            contest.Attempts == WodAttemptRules.First ? CloudWodAttempts.First : CloudWodAttempts.Best,
            contest.OpensAt,
            contest.ClosesAt,
            contest.IsMine,
            contest.MemberCount,
            PlanOf(asWod),
            contest.IsGlobal,
            contest.IsMember)
        {
            IsShared = contest.IsShared,
            Invite = contest.Invite,
            InviteExpiresAt = contest.InviteExpiresAt,
        };
    }

    /// <summary>A workout of the athlete's own, shared by link: the contest it makes is always seven days, best attempt.</summary>
    public static ShareWorkoutRequest ToShareRequest(WorkoutPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        WodRequest asWod = ToRequest(new WodDraft(DateOnly.FromDateTime(DateTime.UtcNow), plan.Name, null, CloudWodKind.Daily, CloudWodAttempts.Best, null, null, plan));
        return new ShareWorkoutRequest(asWod.Title, asWod.Description, asWod.Scoring, asWod.TransitionsIncluded, asWod.TimeCapMs, asWod.Segments);
    }

    public static ContestRequest ToRequest(ContestDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        WodRequest plan = ToRequest(new WodDraft(DateOnly.FromDateTime(draft.OpensAt.UtcDateTime), draft.Title, draft.Description, CloudWodKind.Daily, draft.Attempts, draft.OpensAt, draft.ClosesAt, draft.Plan));
        return new ContestRequest(plan.Title, plan.Description, plan.Scoring, plan.TransitionsIncluded, plan.TimeCapMs, plan.Segments, draft.OpensAt, draft.ClosesAt, plan.Attempts);
    }

    private static WodSegmentDto ToSegment(WorkoutSegment segment)
    {
        (string target, int value) = segment.Target switch
        {
            DistanceTarget distance => (ResultTargets.Meters, distance.Distance.Meters),
            TimeTarget time => (ResultTargets.Time, (int)Math.Round(time.Duration.TotalMilliseconds)),
            CaloriesTarget calories => (ResultTargets.Calories, calories.Calories),
            RepsTarget repetitions => (ResultTargets.Repetitions, repetitions.Repetitions),
            _ => (ResultTargets.None, 0),
        };
        return new WodSegmentDto(
            segment.Machine switch
            {
                MachineType.RowErg => ResultMachines.Row,
                MachineType.SkiErg => ResultMachines.Ski,
                MachineType.BikeErg => ResultMachines.Bike,
                _ => null,
            },
            segment.Activity is ManualActivity manual ? manual.Name : null,
            target,
            value,
            segment.HasRest ? (int)segment.RestAfter.TotalMilliseconds : null,
            segment.TargetStrokeRate,
            segment.Notes,
            (segment.Activity as ManualActivity)?.Movement,
            segment.LoadKilograms,
            segment.StrokeRateCap,
            segment.PaceTarget?.Kind switch
            {
                PaceTargetKind.Fixed => PaceKinds.Fixed,
                PaceTargetKind.FromBest2K => PaceKinds.FromBest2K,
                _ => null,
            },
            segment.PaceTarget is PaceTarget pace ? (int)Math.Round(pace.Value.TotalMilliseconds) : null,
            segment.PaceTarget is PaceTarget margin ? (int)Math.Round(margin.Margin.TotalMilliseconds) : null,
            segment.PowerTarget?.Kind switch
            {
                PowerTargetKind.Fixed => PowerKinds.Watts,
                PowerTargetKind.FromFtp => PowerKinds.FromFtp,
                _ => null,
            },
            segment.PowerTarget?.Value,
            segment.PowerTarget?.MarginPercent);
    }

    /// <summary>A target power as the server sends it; one this app does not understand is left out (it is only a guide).</summary>
    private static PowerTarget? PowerOf(WodSegmentDto segment)
    {
        if (segment.PowerValue is not int value)
        {
            return null;
        }

        try
        {
            return segment.PowerKind switch
            {
                PowerKinds.Watts => PowerTarget.Fixed(value, segment.PowerMarginPercent),
                PowerKinds.FromFtp => PowerTarget.FromFtp(value, segment.PowerMarginPercent),
                _ => null,
            };
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    /// <summary>A target pace as the server sends it; one this app does not understand is left out (it is only a guide).</summary>
    private static PaceTarget? PaceOf(WodSegmentDto segment)
    {
        if (segment.PaceMs is not int value)
        {
            return null;
        }

        TimeSpan? margin = segment.PaceMarginMs is int marginMs ? TimeSpan.FromMilliseconds(marginMs) : null;
        try
        {
            return segment.PaceKind switch
            {
                PaceKinds.Fixed => PaceTarget.Fixed(TimeSpan.FromMilliseconds(value), margin),
                PaceKinds.FromBest2K => PaceTarget.FromBest2K(TimeSpan.FromMilliseconds(value), margin),
                _ => null,
            };
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private static WorkoutPlan? PlanOf(WodResponse wod)
        => PlanOf(wod.Id, wod.Title, wod.Scoring, wod.TransitionsIncluded, wod.TimeCapMs, wod.Segments);

    /// <summary>A plan's session as a workout to do; borrowed, so the athlete saves a copy if they want to keep it.</summary>
    public static WorkoutPlan? PlanOf(PlanSessionDto session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return PlanOf(Guid.NewGuid(), session.Title, session.Scoring, session.TransitionsIncluded, session.TimeCapMs, session.Segments);
    }

    private static WorkoutPlan? PlanOf(Guid id, string title, string scoring, bool transitionsIncluded, int? timeCapMs, IReadOnlyList<WodSegmentDto> wodSegments)
    {
        try
        {
            WorkoutScoring? scored = scoring switch
            {
                ResultScorings.ForTime => new ForTimeScoring(transitionsIncluded ? TransitionTiming.Included : TransitionTiming.Excluded),
                ResultScorings.Intervals => new IntervalsScoring(),
                ResultScorings.Amrap when timeCapMs is int cap => new AmrapScoring(TimeSpan.FromMilliseconds(cap)),
                _ => null,
            };
            List<WorkoutSegment>? segments = [.. wodSegments.Select(SegmentOf).OfType<WorkoutSegment>()];
            if (scored is null || segments.Count == 0 || segments.Count != wodSegments.Count)
            {
                return null;
            }

            return new WorkoutPlan(new WorkoutPlanId(id), title, [new WorkoutBlock(segments, rounds: 1)], scored) { IsBorrowed = true };
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static WorkoutSegment? SegmentOf(WodSegmentDto segment)
    {
        TimeSpan rest = segment.RestAfterMs is int restMs ? TimeSpan.FromMilliseconds(restMs) : TimeSpan.Zero;
        SegmentTarget? target = segment.Target switch
        {
            ResultTargets.Meters => new DistanceTarget(Distance.FromMeters(segment.TargetValue)),
            ResultTargets.Time => new TimeTarget(TimeSpan.FromMilliseconds(segment.TargetValue)),
            ResultTargets.Calories => new CaloriesTarget(segment.TargetValue),
            ResultTargets.Repetitions => new RepsTarget(segment.TargetValue),
            _ => null,
        };
        if (target is null)
        {
            return null;
        }

        MachineType? machine = segment.Machine switch
        {
            ResultMachines.Row => MachineType.RowErg,
            ResultMachines.Ski => MachineType.SkiErg,
            ResultMachines.Bike => MachineType.BikeErg,
            _ => null,
        };
        WorkoutSegment planned = machine is MachineType erg
            ? new WorkoutSegment(erg, target, rest)
            : !string.IsNullOrWhiteSpace(segment.Activity) ? new WorkoutSegment(new ManualActivity(segment.Activity, Movements.Find(segment.Movement)?.Code), target) : throw new ArgumentException("A segment needs a machine or an activity.", nameof(segment));
        PaceTarget? pace = machine is null ? null : PaceOf(segment);
        return planned with
        {
            TargetStrokeRate = segment.TargetStrokeRate,
            StrokeRateCap = machine is null ? null : segment.StrokeRateCap,
            Notes = string.IsNullOrWhiteSpace(segment.Note) ? null : segment.Note,
            LoadKilograms = machine is null ? segment.LoadKg : null,
            PaceTarget = pace,
            PowerTarget = machine is null || pace is not null ? null : PowerOf(segment),
        };
    }
}
