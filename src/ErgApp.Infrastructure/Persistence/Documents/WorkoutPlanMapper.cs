using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.Infrastructure.Persistence.Documents;

/// <summary>Turns a workout plan into its stored form and back, for both done and saved workouts.</summary>
internal static class WorkoutPlanMapper
{
    public static WorkoutPlanDocument ToDocument(WorkoutPlan plan)
    {
        WorkoutScoringDocument scoring = plan.Scoring switch
        {
            AmrapScoring amrap => new WorkoutScoringDocument(ScoringKind.Amrap, amrap.TransitionTiming, amrap.Duration),
            ForTimeScoring forTime => new WorkoutScoringDocument(ScoringKind.ForTime, forTime.TransitionTiming, forTime.TimeCap),
            IntervalsScoring intervals => new WorkoutScoringDocument(ScoringKind.Intervals, intervals.TransitionTiming, null),
            _ => throw new NotSupportedException($"A {plan.Scoring.GetType().Name} cannot be stored."),
        };

        return new WorkoutPlanDocument(
            plan.Id.Value,
            plan.Name,
            scoring,
            [.. plan.Blocks.Select(block => new WorkoutBlockDocument(block.Rounds, [.. block.Segments.Select(ToDocument)]))],
            plan.IsBorrowed ? true : null);
    }

    private static WorkoutSegmentDocument ToDocument(WorkoutSegment segment)
    {
        return new WorkoutSegmentDocument(
            segment.Machine,
            (segment.Activity as ManualActivity)?.Name,
            (segment.Target as DistanceTarget)?.Distance.Meters,
            (segment.Target as TimeTarget)?.Duration,
            (segment.Target as CaloriesTarget)?.Calories,
            segment.HasRest ? segment.RestAfter : null,
            segment.TargetStrokeRate,
            (segment.Split as DistanceTarget)?.Distance.Meters,
            (segment.Split as TimeTarget)?.Duration,
            (segment.Split as CaloriesTarget)?.Calories,
            segment.Notes,
            (segment.Target as RepsTarget)?.Repetitions,
            (segment.Activity as ManualActivity)?.Movement,
            segment.LoadKilograms,
            segment.StrokeRateCap,
            segment.PaceTarget?.Kind,
            segment.PaceTarget?.Value,
            segment.PaceTarget?.Margin,
            segment.PowerTarget?.Kind,
            segment.PowerTarget?.Value,
            segment.PowerTarget?.MarginPercent);
    }

    public static WorkoutPlan ToPlan(WorkoutPlanDocument document)
    {
        WorkoutScoring scoring = document.Scoring.Kind switch
        {
            ScoringKind.Amrap => new AmrapScoring(document.Scoring.TimeCap ?? throw new InvalidWorkoutDocumentException("A stored AMRAP has no time cap.")),
            ScoringKind.ForTime => new ForTimeScoring(document.Scoring.TransitionTiming, document.Scoring.TimeCap),
            ScoringKind.Intervals => new IntervalsScoring(),
            _ => throw new InvalidWorkoutDocumentException($"Unknown stored scoring {document.Scoring.Kind}."),
        };

        return new WorkoutPlan(
            new WorkoutPlanId(document.Id),
            document.Name,
            document.Blocks.Select(block => new WorkoutBlock(block.Segments.Select(ToSegment), block.Rounds)),
            scoring)
        {
            IsBorrowed = document.Borrowed == true,
        };
    }

    private static WorkoutSegment ToSegment(WorkoutSegmentDocument document)
    {
        SegmentActivity activity = (document.Machine, document.ManualActivity) switch
        {
            ({ } machine, null) => new ErgActivity(machine),
            (null, { } name) => new ManualActivity(name, Movements.Find(document.Movement)?.Code),
            _ => throw new InvalidWorkoutDocumentException("A stored segment must be done either on a machine or manually."),
        };

        SegmentTarget target = (document.Meters, document.Duration, document.Calories, document.Repetitions) switch
        {
            ({ } meters, null, null, null) => new DistanceTarget(Distance.FromMeters(meters)),
            (null, { } duration, null, null) => new TimeTarget(duration),
            (null, null, { } calories, null) => new CaloriesTarget(calories),
            (null, null, null, { } repetitions) => new RepsTarget(repetitions),
            _ => throw new InvalidWorkoutDocumentException("A stored segment must have exactly one target."),
        };

        SegmentTarget? split = (document.SplitMeters, document.SplitDuration, document.SplitCalories) switch
        {
            ({ } meters, null, null) => new DistanceTarget(Distance.FromMeters(meters)),
            (null, { } duration, null) => new TimeTarget(duration),
            (null, null, { } calories) => new CaloriesTarget(calories),
            _ => null,
        };

        PaceTarget? pace = (document.PaceKind, document.PaceValue) switch
        {
            (PaceTargetKind.Fixed, { } value) => PaceTarget.Fixed(value, document.PaceMargin),
            (PaceTargetKind.FromBest2K, { } value) => PaceTarget.FromBest2K(value, document.PaceMargin),
            (null, null) => null,
            _ => throw new InvalidWorkoutDocumentException("A stored target pace needs its kind and its value."),
        };

        return new WorkoutSegment(activity, target, document.RestAfter ?? TimeSpan.Zero) { TargetStrokeRate = document.TargetStrokeRate, StrokeRateCap = document.StrokeRateCap, Split = split, Notes = document.Notes, LoadKilograms = document.LoadKilograms, PaceTarget = pace, PowerTarget = pace is null ? PowerOf(document) : null };
    }

    /// <summary>
    /// A target power as it was kept; one this version does not understand is left out, as it is only a guide and a
    /// later version may have written it.
    /// </summary>
    private static PowerTarget? PowerOf(WorkoutSegmentDocument document)
    {
        if (document.Machine is null || document.PowerValue is not int value)
        {
            return null;
        }

        try
        {
            return document.PowerKind switch
            {
                PowerTargetKind.Fixed => PowerTarget.Fixed(value, document.PowerMarginPercent),
                PowerTargetKind.FromFtp => PowerTarget.FromFtp(value, document.PowerMarginPercent),
                _ => null,
            };
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }
}
