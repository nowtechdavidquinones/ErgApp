using System.Collections.Concurrent;

using ErgApp.Application.CompletedWorkouts;
using ErgApp.Domain.Results;

namespace ErgApp.Infrastructure.Persistence;

public sealed class InMemoryCompletedWorkoutRepository : ICompletedWorkoutRepository
{
    private readonly ConcurrentDictionary<CompletedWorkoutId, CompletedWorkout> _workouts = new();

    public Task SaveAsync(CompletedWorkout workout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(workout);
        cancellationToken.ThrowIfCancellationRequested();
        _workouts[workout.Id] = workout;
        return Task.CompletedTask;
    }

    public Task<CompletedWorkout?> FindAsync(CompletedWorkoutId id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(_workouts.GetValueOrDefault(id));
    }

    public Task<IReadOnlyList<CompletedWorkout>> ListAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<CompletedWorkout> newestFirst = [.. _workouts.Values.OrderByDescending(workout => workout.StartedAt)];
        return Task.FromResult(newestFirst);
    }
}
