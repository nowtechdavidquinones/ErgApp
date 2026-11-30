using ErgApp.Application.CompletedWorkouts;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.SavedWorkouts;

/// <summary>The athlete's own workouts: saving them keeps them as favourites if they were, and the list puts the last used first.</summary>
public sealed class WorkoutLibrary(ISavedWorkoutRepository savedWorkouts, ICompletedWorkoutRepository completedWorkouts, TimeProvider timeProvider)
{
    public async Task<SavedWorkout> SaveAsync(WorkoutPlan plan, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        SavedWorkout? existing = await savedWorkouts.FindAsync(plan.Id, cancellationToken);
        SavedWorkout saved = new(plan, timeProvider.GetUtcNow(), existing?.IsFavorite ?? false);
        await savedWorkouts.SaveAsync(saved, cancellationToken);
        return saved;
    }

    public async Task<IReadOnlyList<SavedWorkoutEntry>> ListAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<SavedWorkout> saved = await savedWorkouts.ListAsync(cancellationToken);
        IReadOnlyList<CompletedWorkout> done = await completedWorkouts.ListAsync(cancellationToken);
        Dictionary<WorkoutPlanId, CompletedWorkout> lastDone = done
            .Where(workout => !workout.IsManualEntry)
            .GroupBy(workout => workout.Plan.Id)
            .ToDictionary(group => group.Key, group => group.MaxBy(workout => workout.StartedAt)!);

        return [.. saved
            .Select(workout => new SavedWorkoutEntry(workout, lastDone.GetValueOrDefault(workout.Id)))
            .OrderByDescending(entry => entry.LastTouchedAt)];
    }

    public async Task SetFavoriteAsync(WorkoutPlanId id, bool isFavorite, CancellationToken cancellationToken)
    {
        SavedWorkout? existing = await savedWorkouts.FindAsync(id, cancellationToken);
        if (existing is not null && existing.IsFavorite != isFavorite)
        {
            await savedWorkouts.SaveAsync(existing with { IsFavorite = isFavorite }, cancellationToken);
        }
    }

    public Task DeleteAsync(WorkoutPlanId id, CancellationToken cancellationToken) => savedWorkouts.DeleteAsync(id, cancellationToken);
}
