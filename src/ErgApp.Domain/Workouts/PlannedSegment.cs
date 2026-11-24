namespace ErgApp.Domain.Workouts;

public sealed record PlannedSegment(int Position, int Block, int Round, WorkoutSegment Segment);
