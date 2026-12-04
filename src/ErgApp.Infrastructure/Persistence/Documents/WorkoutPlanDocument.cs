namespace ErgApp.Infrastructure.Persistence.Documents;

internal sealed record WorkoutPlanDocument(
    Guid Id,
    string Name,
    WorkoutScoringDocument Scoring,
    IReadOnlyList<WorkoutBlockDocument> Blocks,
    bool? Borrowed = null);
