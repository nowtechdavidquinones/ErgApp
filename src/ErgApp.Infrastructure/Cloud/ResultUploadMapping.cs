using ErgApp.Contracts.V1.Results;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Infrastructure.Cloud;

/// <summary>A finished workout in the server's words. The server works out the totals and the score itself.</summary>
internal static class ResultUploadMapping
{
    private const int MaximumNameLength = 80;
    private const int MaximumActivityLength = 60;

    /// <summary>The traces travel with the result only while they stay small: the server takes a request of up to 1 MB.</summary>
    private const int MostTraceCharacters = 600_000;

    public static UploadResultRequest ToRequest(CompletedWorkout workout, Guid? boxId, Guid? wodId = null, Guid? contestId = null)
    {
        ArgumentNullException.ThrowIfNull(workout);
        return new UploadResultRequest(
            workout.Id.Value,
            boxId,
            Cut(workout.Plan.Name, MaximumNameLength),
            workout.IsManualEntry ? ResultOrigins.Manual : ResultOrigins.Monitor,
            workout.Plan.Scoring switch
            {
                IntervalsScoring => ResultScorings.Intervals,
                AmrapScoring => ResultScorings.Amrap,
                _ => ResultScorings.ForTime,
            },
            workout.Plan.TransitionTiming == TransitionTiming.Included,
            workout.Plan.OneRound.Count,
            workout.IsInterrupted,
            workout.StartedAt,
            WithinSize([.. workout.Results.Select(ToSegment)]),
            wodId,
            contestId,
            workout.IsScaled,
            workout.IsHidden);
    }

    private static IReadOnlyList<ResultSegmentDto> WithinSize(IReadOnlyList<ResultSegmentDto> segments)
        => segments.Sum(segment => segment.Trace?.Length ?? 0) <= MostTraceCharacters ? segments : [.. segments.Select(segment => segment with { Trace = null })];

    private static ResultSegmentDto ToSegment(SegmentResult result)
    {
        WorkoutSegment segment = result.Segment;
        SegmentMeasurement measurement = result.Measurement;
        (string target, int value) = segment.Target switch
        {
            DistanceTarget distance => (ResultTargets.Meters, distance.Distance.Meters),
            TimeTarget time => (ResultTargets.Time, (int)Math.Round(time.Duration.TotalMilliseconds)),
            CaloriesTarget calories => (ResultTargets.Calories, calories.Calories),
            RepsTarget repetitions => (ResultTargets.Repetitions, repetitions.Repetitions),
            _ => (ResultTargets.None, 0),
        };

        // An activity off the machines keeps its distance, time or repetitions as its target, as the WOD has it.
        string? activity = segment.Activity is ManualActivity manual ? Cut(manual.Name, MaximumActivityLength) : null;

        SegmentDetails details = measurement.Details;
        return new ResultSegmentDto(
            segment.Machine switch
            {
                MachineType.RowErg => ResultMachines.Row,
                MachineType.SkiErg => ResultMachines.Ski,
                MachineType.BikeErg => ResultMachines.Bike,
                _ => null,
            },
            activity,
            target,
            value,
            result.StartedAt,
            (int)Math.Round(measurement.ElapsedTime.TotalMilliseconds),
            measurement.Distance.Meters,
            measurement.Calories,
            measurement.AverageStrokeRate,
            measurement.AverageWatts,
            measurement.AverageHeartRate,
            details.StrokeCount,
            details.DragFactor,
            details.MaximumWatts,
            details.MaximumHeartRate,
            result.IsPartial,
            (segment.Activity as ManualActivity)?.Movement,
            segment.LoadKilograms,
            segment.Target is RepsTarget ? measurement.Repetitions : null,
            segment.Machine is null ? null : Persistence.Documents.StrokeTraceText.Of(result.Trace),
            segment.Machine is null ? null : TechniqueMapping.ToText(details.Technique));
    }

    private static string Cut(string text, int length) => text.Length <= length ? text : text[..length].TrimEnd();
}
