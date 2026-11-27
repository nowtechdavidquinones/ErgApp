using ErgApp.Domain.Results;

namespace ErgApp.Application.CompletedWorkouts;

public interface ICompletedWorkoutRepository
{
    Task SaveAsync(CompletedWorkout workout, CancellationToken cancellationToken);

    Task<CompletedWorkout?> FindAsync(CompletedWorkoutId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<CompletedWorkout>> ListAsync(CancellationToken cancellationToken);

    Task DeleteAsync(CompletedWorkoutId id, CancellationToken cancellationToken);
}
