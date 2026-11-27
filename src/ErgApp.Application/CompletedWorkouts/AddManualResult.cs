using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.CompletedWorkouts;

/// <summary>What the monitor's screen showed, typed in by hand when Bluetooth could not be used.</summary>
public sealed record ManualResult(
    MachineType Machine,
    Distance Distance,
    TimeSpan Time,
    DateTimeOffset FinishedAt,
    int Calories = 0,
    int AverageStrokeRate = 0,
    int AverageWatts = 0,
    int? AverageHeartRate = null,
    string? PhotoFileName = null);

/// <summary>Saves a result typed in by hand as a one-segment workout, marked as such and with its photo, if any.</summary>
public sealed class AddManualResult(ICompletedWorkoutRepository repository)
{
    public async Task<CompletedWorkout> ExecuteAsync(ManualResult result, string name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        WorkoutSegment segment = new(result.Machine, new DistanceTarget(result.Distance));
        WorkoutPlan plan = new(WorkoutPlanId.New(), name, [new WorkoutBlock([segment], rounds: 1)], new ForTimeScoring(TransitionTiming.Included));
        SegmentMeasurement measurement = new(result.Distance, result.Time, result.Calories, result.AverageStrokeRate, result.AverageWatts, result.AverageHeartRate);
        DateTimeOffset startedAt = result.FinishedAt - result.Time;
        CompletedWorkout workout = new(CompletedWorkoutId.New(), plan, [new SegmentResult(segment, startedAt, measurement)], startedAt)
        {
            IsManualEntry = true,
            PhotoFileName = result.PhotoFileName,
        };
        await repository.SaveAsync(workout, cancellationToken);
        return workout;
    }
}
