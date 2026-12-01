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
    WodLinkDocument? Wod = null,
    ContestLinkDocument? Contest = null,
    bool IsScaled = false,
    bool IsHidden = false);

internal sealed record WodLinkDocument(Guid WodId, Guid BoxId, string Title);

internal sealed record ContestLinkDocument(Guid ContestId, string Title);
