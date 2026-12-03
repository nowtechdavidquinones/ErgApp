using ErgApp.Domain.Machines;
using ErgApp.Domain.Workouts;

namespace ErgApp.Infrastructure.Persistence.Documents;

internal sealed record WorkoutSegmentDocument(
    MachineType? Machine = null,
    string? ManualActivity = null,
    int? Meters = null,
    TimeSpan? Duration = null,
    int? Calories = null,
    TimeSpan? RestAfter = null,
    int? TargetStrokeRate = null,
    int? SplitMeters = null,
    TimeSpan? SplitDuration = null,
    int? SplitCalories = null,
    string? Notes = null,
    int? Repetitions = null,
    string? Movement = null,
    double? LoadKilograms = null,
    int? StrokeRateCap = null,
    PaceTargetKind? PaceKind = null,
    TimeSpan? PaceValue = null,
    TimeSpan? PaceMargin = null,
    PowerTargetKind? PowerKind = null,
    int? PowerValue = null,
    int? PowerMarginPercent = null);
