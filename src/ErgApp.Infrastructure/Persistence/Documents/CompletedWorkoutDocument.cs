namespace ErgApp.Infrastructure.Persistence.Documents;

internal sealed record CompletedWorkoutDocument(
    int Version,
    Guid Id,
    DateTimeOffset StartedAt,
    WorkoutPlanDocument Plan,
    IReadOnlyList<SegmentResultDocument> Results,
    bool IsInterrupted = false,
    bool IsManualEntry = false,
    string? PhotoFileName = null,
    WodLinkDocument? Wod = null);

internal sealed record WodLinkDocument(Guid WodId, Guid BoxId, string Title);
