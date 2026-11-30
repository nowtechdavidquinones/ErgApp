using ErgApp.Application.SavedWorkouts;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Tests.Fakes;

internal sealed class FakeSavedWorkoutRepository : ISavedWorkoutRepository
{
    private readonly List<SavedWorkout> _saved = [];

    public IReadOnlyList<SavedWorkout> Saved => _saved;

    public Task SaveAsync(SavedWorkout workout, CancellationToken cancellationToken)
    {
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

    public Task<SavedWorkout?> FindAsync(WorkoutPlanId id, CancellationToken cancellationToken)
    {
        return Task.FromResult(_saved.FirstOrDefault(workout => workout.Id == id));
    }

    public Task<IReadOnlyList<SavedWorkout>> ListAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<SavedWorkout>>([.. _saved]);
    }

    public Task DeleteAsync(WorkoutPlanId id, CancellationToken cancellationToken)
    {
        _saved.RemoveAll(workout => workout.Id == id);
        return Task.CompletedTask;
    }
}
