using ErgApp.Domain.Machines;

namespace ErgApp.Infrastructure.Persistence.Documents;

internal sealed record WorkoutSegmentDocument(
    MachineType? Machine = null,
    string? ManualActivity = null,
    int? Meters = null,
    TimeSpan? Duration = null,
    int? Calories = null,
    TimeSpan? RestAfter = null);
