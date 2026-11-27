namespace ErgApp.Infrastructure.Persistence.Documents;

internal sealed record CompletedWorkoutDocument(
    int Version,
    Guid Id,
    DateTimeOffset StartedAt,
    WorkoutPlanDocument Plan,
    IReadOnlyList<SegmentResultDocument> Results,
    bool IsInterrupted = false,
    bool IsManualEntry = false,
    string? PhotoFileName = null);
