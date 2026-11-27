using System.Text.Json;

using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Infrastructure.Persistence.Documents;

internal static class CompletedWorkoutSerializer
{
    public const int CurrentVersion = 1;

    public static string Serialize(CompletedWorkout workout)
    {
        ArgumentNullException.ThrowIfNull(workout);

        CompletedWorkoutDocument document = new(
            CurrentVersion,
            workout.Id.Value,
            workout.StartedAt,
            ToDocument(workout.Plan),
            [.. workout.Results.Select(ToDocument)],
            workout.IsInterrupted,
            workout.IsManualEntry,
            workout.PhotoFileName);

        return JsonSerializer.Serialize(document, PersistenceJsonContext.Default.CompletedWorkoutDocument);
    }

    public static CompletedWorkout Deserialize(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);

        try
        {
            CompletedWorkoutDocument document = JsonSerializer.Deserialize(json, PersistenceJsonContext.Default.CompletedWorkoutDocument)
                ?? throw new InvalidWorkoutDocumentException("The stored workout is empty.");

            if (document.Version != CurrentVersion)
            {
                throw new InvalidWorkoutDocumentException($"The stored workout has version {document.Version}, but only version {CurrentVersion} can be read.");
            }

            WorkoutPlan plan = ToPlan(document.Plan);
            IEnumerable<SegmentResult> results = document.Results.Select((result, index) => ToResult(result, plan, index + 1));
            return new CompletedWorkout(new CompletedWorkoutId(document.Id), plan, results, document.StartedAt, document.IsInterrupted)
            {
                IsManualEntry = document.IsManualEntry,
                PhotoFileName = document.PhotoFileName,
            };
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or NotSupportedException)
        {
            throw new InvalidWorkoutDocumentException("The stored workout cannot be read.", exception);
        }
    }

    private static WorkoutPlanDocument ToDocument(WorkoutPlan plan)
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
            [.. plan.Blocks.Select(block => new WorkoutBlockDocument(block.Rounds, [.. block.Segments.Select(ToDocument)]))]);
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
            segment.Notes);
    }

    private static SegmentResultDocument ToDocument(SegmentResult result)
    {
        SegmentMeasurement measurement = result.Measurement;
        return new SegmentResultDocument(
            result.StartedAt,
            result.IsPartial,
            measurement.Distance.Meters,
            measurement.ElapsedTime,
            measurement.Calories,
            measurement.AverageStrokeRate,
            measurement.AverageWatts,
            measurement.AverageHeartRate,
            measurement.Details.StrokeCount,
            measurement.Details.MaximumWatts,
            measurement.Details.MaximumHeartRate,
            measurement.Details.DragFactor);
    }

    private static WorkoutPlan ToPlan(WorkoutPlanDocument document)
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
            scoring);
    }

    private static WorkoutSegment ToSegment(WorkoutSegmentDocument document)
    {
        SegmentActivity activity = (document.Machine, document.ManualActivity) switch
        {
            ({ } machine, null) => new ErgActivity(machine),
            (null, { } name) => new ManualActivity(name),
            _ => throw new InvalidWorkoutDocumentException("A stored segment must be done either on a machine or manually."),
        };

        SegmentTarget target = (document.Meters, document.Duration, document.Calories) switch
        {
            ({ } meters, null, null) => new DistanceTarget(Distance.FromMeters(meters)),
            (null, { } duration, null) => new TimeTarget(duration),
            (null, null, { } calories) => new CaloriesTarget(calories),
            _ => throw new InvalidWorkoutDocumentException("A stored segment must have exactly one target."),
        };

        SegmentTarget? split = (document.SplitMeters, document.SplitDuration, document.SplitCalories) switch
        {
            ({ } meters, null, null) => new DistanceTarget(Distance.FromMeters(meters)),
            (null, { } duration, null) => new TimeTarget(duration),
            (null, null, { } calories) => new CaloriesTarget(calories),
            _ => null,
        };

        return new WorkoutSegment(activity, target, document.RestAfter ?? TimeSpan.Zero) { TargetStrokeRate = document.TargetStrokeRate, Split = split, Notes = document.Notes };
    }

    private static SegmentResult ToResult(SegmentResultDocument document, WorkoutPlan plan, int position)
    {
        PlannedSegment planned = plan.SegmentAt(position)
            ?? throw new InvalidWorkoutDocumentException("A stored workout has more results than its plan has segments.");

        SegmentMeasurement measurement = new(
            Distance.FromMeters(document.Meters),
            document.ElapsedTime,
            document.Calories,
            document.AverageStrokeRate,
            document.AverageWatts,
            document.AverageHeartRate)
        {
            Details = new SegmentDetails(document.StrokeCount, document.MaximumWatts, document.MaximumHeartRate, document.DragFactor),
        };

        return new SegmentResult(planned.Segment, document.StartedAt, measurement, document.IsPartial);
    }
}
