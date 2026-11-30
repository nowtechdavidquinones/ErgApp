namespace ErgApp.Infrastructure.Persistence.Documents;

internal sealed record SavedWorkoutDocument(
    int Version,
    WorkoutPlanDocument Plan,
    DateTimeOffset SavedAt,
    bool IsFavorite = false);
