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

/// <summary>Why a result typed in by hand cannot go to a WOD.</summary>
public enum ManualWodProblem
{
    None = 0,

    /// <summary>The WOD is not a single piece on one machine: only the monitor counts for it.</summary>
    NotTypeable = 1,

    /// <summary>A WOD needs the photo of the monitor, for the coach to approve it.</summary>
    PhotoMissing = 2,

    /// <summary>The meters are not the WOD's.</summary>
    OtherDistance = 3,

    /// <summary>The time is not the WOD's.</summary>
    OtherTime = 4,

    /// <summary>The calories are not the WOD's.</summary>
    OtherCalories = 5,
}

/// <summary>
/// The box's rule for a result typed in by hand (the server's too): it counts for a WOD only when the WOD is a single
/// piece on one machine, for time, distance or calories, with the photo of the monitor; then a coach approves it.
/// </summary>
public static class ManualWod
{
    public static bool TakesTypedResult(WorkoutPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return plan.Scoring is ForTimeScoring
            && plan.Blocks is [{ Rounds: 1, Segments: [{ Machine: not null, Target: DistanceTarget or TimeTarget or CaloriesTarget }] }];
    }

    /// <summary>The WOD's only piece, when it takes a result typed in by hand.</summary>
    public static WorkoutSegment? PieceOf(WorkoutPlan plan) => TakesTypedResult(plan) ? plan.Blocks[0].Segments[0] : null;

    /// <summary>What stops this result from going to this WOD: the piece's target is the figure the monitor stopped at.</summary>
    public static ManualWodProblem Check(WorkoutPlan plan, ManualResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (PieceOf(plan) is not { Machine: MachineType machine } piece || machine != result.Machine)
        {
            return ManualWodProblem.NotTypeable;
        }

        if (string.IsNullOrEmpty(result.PhotoFileName))
        {
            return ManualWodProblem.PhotoMissing;
        }

        return piece.Target switch
        {
            DistanceTarget distance when distance.Distance != result.Distance => ManualWodProblem.OtherDistance,
            TimeTarget time when time.Duration != result.Time => ManualWodProblem.OtherTime,
            CaloriesTarget calories when calories.Calories != result.Calories => ManualWodProblem.OtherCalories,
            _ => ManualWodProblem.None,
        };
    }
}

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

    /// <summary>
    /// A result typed in by hand for the box's WOD: the WOD's own plan with what the monitor showed, linked to it so it
    /// goes to the box and waits for a coach. <see cref="ManualWod.Check"/> has to pass first.
    /// </summary>
    public async Task<CompletedWorkout> ExecuteForWodAsync(ManualResult result, WorkoutPlan plan, WodLink wod, bool scaled, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(wod);
        if (ManualWod.Check(plan, result) != ManualWodProblem.None)
        {
            throw new ArgumentException("This result cannot go to this WOD.", nameof(result));
        }

        WorkoutSegment piece = plan.Blocks[0].Segments[0];
        SegmentMeasurement measurement = new(result.Distance, result.Time, result.Calories, result.AverageStrokeRate, result.AverageWatts, result.AverageHeartRate);
        DateTimeOffset startedAt = result.FinishedAt - result.Time;
        CompletedWorkout workout = new(CompletedWorkoutId.New(), plan, [new SegmentResult(piece, startedAt, measurement)], startedAt)
        {
            IsManualEntry = true,
            PhotoFileName = result.PhotoFileName,
            Wod = wod,
            IsScaled = scaled,
        };
        await repository.SaveAsync(workout, cancellationToken);
        return workout;
    }
}
