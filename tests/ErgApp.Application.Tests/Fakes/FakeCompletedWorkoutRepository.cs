using ErgApp.Application.CompletedWorkouts;
using ErgApp.Domain.Results;

namespace ErgApp.Application.Tests.Fakes;

internal sealed class FakeCompletedWorkoutRepository : ICompletedWorkoutRepository
{
    private readonly List<CompletedWorkout> _saved = [];

    public IReadOnlyList<CompletedWorkout> Saved => _saved;

    public Task SaveAsync(CompletedWorkout workout, CancellationToken cancellationToken)
    {
        _saved.Add(workout);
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
