using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;
using ErgApp.Infrastructure.Persistence;

namespace ErgApp.Infrastructure.Tests.Persistence;

public sealed class InMemoryCompletedWorkoutRepositoryTests
{
    private static readonly DateTimeOffset s_morning = new(2026, 11, 24, 8, 0, 0, TimeSpan.Zero);

    private readonly InMemoryCompletedWorkoutRepository _repository = new();

    [Fact]
    public async Task FindAsync_ReturnsASavedWorkout()
    {
        CompletedWorkout workout = Workout(s_morning);
        await _repository.SaveAsync(workout, CancellationToken.None);

        Assert.Same(workout, await _repository.FindAsync(workout.Id, CancellationToken.None));
    }

    [Fact]
    public async Task FindAsync_WithAnUnknownId_ReturnsNothing()
    {
        Assert.Null(await _repository.FindAsync(CompletedWorkoutId.New(), CancellationToken.None));
    }

    [Fact]
    public async Task ListAsync_ReturnsTheNewestFirst()
    {
        CompletedWorkout morning = Workout(s_morning);
        CompletedWorkout evening = Workout(s_morning.AddHours(10));
        await _repository.SaveAsync(morning, CancellationToken.None);
        await _repository.SaveAsync(evening, CancellationToken.None);

        Assert.Equal([evening, morning], await _repository.ListAsync(CancellationToken.None));
    }

    [Fact]
    public async Task SaveAsync_TheSameWorkoutTwice_KeepsOneCopy()
    {
        CompletedWorkout workout = Workout(s_morning);
        await _repository.SaveAsync(workout, CancellationToken.None);
        await _repository.SaveAsync(workout, CancellationToken.None);

        Assert.Single(await _repository.ListAsync(CancellationToken.None));
    }

    private static CompletedWorkout Workout(DateTimeOffset startedAt)
    {
        WorkoutSegment row = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500)));
        WorkoutPlan plan = new("Remo", [row], TransitionTiming.Included);
        SegmentResult result = new(row, startedAt, new SegmentMeasurement(Distance.FromMeters(500), TimeSpan.FromMinutes(2), 25, 28, 200, null));
        return new CompletedWorkout(CompletedWorkoutId.New(), plan, [result]);
    }
}
