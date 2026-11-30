using ErgApp.Domain.Workouts;

namespace ErgApp.Application.SavedWorkouts;

/// <summary>A workout the athlete keeps to do again; it shares its plan's id with every time it was done.</summary>
public sealed record SavedWorkout(WorkoutPlan Plan, DateTimeOffset SavedAt, bool IsFavorite = false)
{
    public WorkoutPlanId Id => Plan.Id;
}
