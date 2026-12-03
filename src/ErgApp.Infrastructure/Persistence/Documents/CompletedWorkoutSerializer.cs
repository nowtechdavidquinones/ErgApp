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
            WorkoutPlanMapper.ToDocument(workout.Plan),
            [.. workout.Results.Select(ToDocument)],
            workout.IsInterrupted,
            workout.IsManualEntry,
            workout.PhotoFileName,
            workout.Wod is { } wod ? new WodLinkDocument(wod.WodId, wod.BoxId, wod.Title) : null,
            workout.Contest is { } contest ? new ContestLinkDocument(contest.ContestId, contest.Title) : null,
            workout.IsScaled,
            workout.IsHidden);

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

            WorkoutPlan plan = WorkoutPlanMapper.ToPlan(document.Plan);
            IEnumerable<SegmentResult> results = document.Results.Select((result, index) => ToResult(result, plan, index + 1));
            return new CompletedWorkout(new CompletedWorkoutId(document.Id), plan, results, document.StartedAt, document.IsInterrupted)
            {
                IsManualEntry = document.IsManualEntry,
                PhotoFileName = document.PhotoFileName,
                Wod = document.Wod is { WodId: var wodId, BoxId: var boxId } link && wodId != Guid.Empty && boxId != Guid.Empty
                    ? new WodLink(wodId, boxId, link.Title ?? string.Empty)
                    : null,
                Contest = document.Contest is { ContestId: var contestId } contest && contestId != Guid.Empty
                    ? new ContestLink(contestId, contest.Title ?? string.Empty)
                    : null,
                IsScaled = document.IsScaled,
                IsHidden = document.IsHidden,
            };
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or NotSupportedException)
        {
            throw new InvalidWorkoutDocumentException("The stored workout cannot be read.", exception);
        }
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
            measurement.Details.DragFactor,
            measurement.Splits.Count == 0 ? null : [.. measurement.Splits.Select(split => new SplitDocument(
                split.Number,
                split.Distance.Meters,
                split.ElapsedTime,
                split.AverageStrokeRate,
                split.AverageWatts,
                split.Calories,
                split.HeartRate))],
            measurement.Repetitions,
            StrokeTraceText.Of(result.Trace),
            result.PaceBand?.Target,
            result.PaceBand?.Margin,
            measurement.Details.Technique is StrokeTechnique technique
                ? new TechniqueDocument(
                    technique.Strokes,
                    technique.DriveLengthMeters,
                    technique.AverageForceNewtons,
                    technique.PeakForceNewtons,
                    technique.MaximumForceNewtons,
                    technique.DriveTime,
                    technique.RecoveryTime,
                    technique.WorkJoules,
                    technique.ForceCurve.Count == 0 ? null : technique.ForceCurve)
                : null,
            result.PowerBand?.Target,
            result.PowerBand?.MarginPercent);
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
            Details = new SegmentDetails(document.StrokeCount, document.MaximumWatts, document.MaximumHeartRate, document.DragFactor, Technique(document.Technique)),
            Splits = [.. (document.Splits ?? []).Select(split => new SplitMeasurement(
                split.Number,
                Distance.FromMeters(split.Meters),
                split.ElapsedTime,
                split.AverageStrokeRate,
                split.AverageWatts,
                split.Calories,
                split.HeartRate))],
            Repetitions = document.Repetitions,
        };

        PaceBand? band = document.TargetPace is TimeSpan target && document.PaceMargin is TimeSpan margin && target > TimeSpan.Zero && margin > TimeSpan.Zero && planned.Segment.Machine is not null
            ? new PaceBand(target, margin)
            : null;
        PowerBand? power = band is null && document.TargetWatts is int watts && document.PowerMarginPercent is int percent && planned.Segment.Machine is not null
            && watts is >= PowerTarget.LowestWatts and <= PowerTarget.HighestWatts && percent is >= PowerTarget.SmallestMarginPercent and <= PowerTarget.LargestMarginPercent
            ? new PowerBand(watts, percent)
            : null;
        return new SegmentResult(planned.Segment, document.StartedAt, measurement, document.IsPartial) { Trace = StrokeTraceText.From(document.Trace), PaceBand = band, PowerBand = power };
    }

    /// <summary>The stored technique; one that no longer reads (a curve of another length) is left out rather than losing the workout.</summary>
    private static StrokeTechnique? Technique(TechniqueDocument? document)
    {
        if (document is null || document.Strokes <= 0)
        {
            return null;
        }

        try
        {
            return new StrokeTechnique(
                document.Strokes,
                document.DriveLengthMeters,
                document.AverageForceNewtons,
                document.PeakForceNewtons,
                document.MaximumForceNewtons,
                document.DriveTime,
                document.RecoveryTime,
                document.WorkJoules,
                document.ForceCurve);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
