using ErgApp.Domain.Machines;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.CompletedWorkouts;

/// <summary>A standard Concept2 test: a distance done as fast as possible, or a time with as many metres as possible.</summary>
public sealed record BenchmarkEvent(int Meters, TimeSpan Time)
{
    public bool IsDistance => Meters > 0;

    public static IReadOnlyList<BenchmarkEvent> All { get; } =
    [
        new(500, TimeSpan.Zero), new(1000, TimeSpan.Zero), new(2000, TimeSpan.Zero), new(5000, TimeSpan.Zero), new(6000, TimeSpan.Zero),
        new(10_000, TimeSpan.Zero), new(21_097, TimeSpan.Zero), new(42_195, TimeSpan.Zero),
        new(0, TimeSpan.FromMinutes(1)), new(0, TimeSpan.FromMinutes(4)), new(0, TimeSpan.FromMinutes(30)), new(0, TimeSpan.FromMinutes(60)),
    ];
}

/// <summary>The athlete's best in one test on one machine: the time for a distance, or the metres for a time.</summary>
public sealed record PersonalBest(MachineType Machine, BenchmarkEvent Event, TimeSpan Time, int Meters, DateTimeOffset DoneAt, CompletedWorkoutId WorkoutId);

/// <summary>
/// Personal bests from the phone's history (which can bring the cloud's too): a single piece on one machine whose
/// target is a standard test, finished. Worked out each time, so a deleted workout takes its best with it.
/// </summary>
public static class PersonalBests
{
    public static IReadOnlyList<PersonalBest> Of(IEnumerable<CompletedWorkout> workouts)
    {
        ArgumentNullException.ThrowIfNull(workouts);
        return [.. workouts
            .Select(Test)
            .OfType<PersonalBest>()
            .GroupBy(best => (best.Machine, best.Event))
            .Select(group => group.OrderBy(best => best.Event.IsDistance ? best.Time.Ticks : -best.Meters).ThenBy(best => best.DoneAt).First())
            .OrderBy(best => best.Machine)
            .ThenBy(best => best.Event.IsDistance ? 0 : 1)
            .ThenBy(best => best.Event.Meters)
            .ThenBy(best => best.Event.Time)];
    }

    /// <summary>Every time the athlete did this test on this machine, oldest first: how they got to their best.</summary>
    public static IReadOnlyList<PersonalBest> Attempts(IEnumerable<CompletedWorkout> workouts, MachineType machine, BenchmarkEvent test)
    {
        ArgumentNullException.ThrowIfNull(workouts);
        return [.. workouts
            .Select(Test)
            .OfType<PersonalBest>()
            .Where(attempt => attempt.Machine == machine && attempt.Event == test)
            .OrderBy(attempt => attempt.DoneAt)];
    }

    /// <summary>Whether this workout is now the best in its test (the first time counts as a best too).</summary>
    public static bool IsNewBest(CompletedWorkout workout, IEnumerable<CompletedWorkout> all)
    {
        ArgumentNullException.ThrowIfNull(all);
        return Test(workout) is PersonalBest mine
            && Of(all.Append(workout).DistinctBy(other => other.Id)).Any(best => best.WorkoutId == mine.WorkoutId);
    }

    private static PersonalBest? Test(CompletedWorkout workout)
    {
        if (workout.IsInterrupted || workout.Plan.IsAmrap
            || workout.Plan.OneRound.Count != 1 || workout.Results.Count != 1 || !workout.IsFinished)
        {
            return null;
        }

        WorkoutSegment segment = workout.Plan.OneRound[0].Segment;
        if (segment.Machine is not MachineType machine)
        {
            return null;
        }

        SegmentMeasurement done = workout.Results[0].Measurement;
        BenchmarkEvent? test = segment.Target switch
        {
            DistanceTarget distance => BenchmarkEvent.All.FirstOrDefault(candidate => candidate.Meters == distance.Distance.Meters),
            TimeTarget time => BenchmarkEvent.All.FirstOrDefault(candidate => candidate.Time == time.Duration),
            _ => null,
        };
        return test is null ? null : new PersonalBest(machine, test, done.ElapsedTime, done.Distance.Meters, workout.StartedAt, workout.Id);
    }
}
