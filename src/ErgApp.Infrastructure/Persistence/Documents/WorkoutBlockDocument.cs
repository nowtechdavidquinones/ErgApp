namespace ErgApp.Infrastructure.Persistence.Documents;

internal sealed record WorkoutBlockDocument(int Rounds, IReadOnlyList<WorkoutSegmentDocument> Segments);
