using ErgApp.Domain.Workouts;

namespace ErgApp.Infrastructure.Persistence.Documents;

internal sealed record WorkoutScoringDocument(ScoringKind Kind, TransitionTiming TransitionTiming, TimeSpan? TimeCap = null);
