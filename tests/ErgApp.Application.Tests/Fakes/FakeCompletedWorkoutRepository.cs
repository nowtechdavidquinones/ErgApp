using ErgApp.Application.CompletedWorkouts;
using ErgApp.Domain.Results;

namespace ErgApp.Application.Tests.Fakes;

internal sealed class FakeCompletedWorkoutRepository : ICompletedWorkoutRepository
{
    private readonly List<CompletedWorkout> _saved = [];

    public IReadOnlyList<CompletedWorkout> Saved => _saved;

    public int SaveCount { get; private set; }

    /// <summary>Like the real store, saving the same workout again replaces it.</summary>
    public Task SaveAsync(CompletedWorkout workout, CancellationToken cancellationToken)
    {
        SaveCount++;
        int index = _saved.FindIndex(saved => saved.Id == workout.Id);
        if (index >= 0)
        {
            _saved[index] = workout;
        }
        else
        {
            _saved.Add(workout);
        }

        return Task.CompletedTask;
    }

    public Task DeleteAsync(CompletedWorkoutId id, CancellationToken cancellationToken)
    {
        _saved.RemoveAll(workout => workout.Id == id);
        return Task.CompletedTask;
    }

    public Task<CompletedWorkout?> FindAsync(CompletedWorkoutId id, CancellationToken cancellationToken)
    {
        return Task.FromResult(_saved.FirstOrDefault(workout => workout.Id == id));
    }

    public Task<IReadOnlyList<CompletedWorkout>> ListAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<CompletedWorkout>>([.. _saved]);
    }
}
