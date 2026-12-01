using System.Globalization;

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

    public static UploadResultRequest ToRequest(CompletedWorkout workout, Guid? boxId)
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
            [.. workout.Results.Select(ToSegment)]);
    }

    private static ResultSegmentDto ToSegment(SegmentResult result)
    {
        WorkoutSegment segment = result.Segment;
        SegmentMeasurement measurement = result.Measurement;
        (string target, int value) = segment.Target switch
        {
            DistanceTarget distance => (ResultTargets.Meters, distance.Distance.Meters),
            TimeTarget time => (ResultTargets.Time, (int)Math.Round(time.Duration.TotalMilliseconds)),
            CaloriesTarget calories => (ResultTargets.Calories, calories.Calories),
            _ => (ResultTargets.None, 0),
        };

        string? activity = null;
        if (segment.Activity is ManualActivity manual)
        {
            // The server takes an activity with a time or nothing: a distance (run 400 m) goes in its name.
            activity = target == ResultTargets.Meters ? $"{manual.Name} {value.ToString(CultureInfo.InvariantCulture)} m" : manual.Name;
            activity = Cut(activity, MaximumActivityLength);
            (target, value) = target == ResultTargets.Time ? (target, value) : (ResultTargets.None, 0);
        }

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
            result.IsPartial);
    }

    private static string Cut(string text, int length) => text.Length <= length ? text : text[..length].TrimEnd();
}
