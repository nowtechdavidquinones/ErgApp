using ErgApp.Domain.Workouts;

namespace ErgApp.Application.SavedWorkouts;

public interface ISavedWorkoutRepository
{
    /// <summary>Saving a workout with the same id again replaces it.</summary>
    Task SaveAsync(SavedWorkout workout, CancellationToken cancellationToken);

    Task<SavedWorkout?> FindAsync(WorkoutPlanId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<SavedWorkout>> ListAsync(CancellationToken cancellationToken);

    Task DeleteAsync(WorkoutPlanId id, CancellationToken cancellationToken);
}
