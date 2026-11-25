using ErgApp.Domain.Workouts;

namespace ErgApp.App.Home;

public sealed record WorkoutTemplate(string Name, string Description, WorkoutPlan Plan);
