namespace ErgApp.Domain.Workouts;

/// <summary>How a movement is usually counted: repetitions, a distance or a time.</summary>
public enum MovementMeasure
{
    Repetitions,
    Distance,
    Time,
}

/// <summary>A movement of the catalogue: its stable code (what plans and results keep), how it is counted and whether it takes a load.</summary>
public sealed record Movement(string Code, MovementMeasure Measure, bool TakesLoad);

/// <summary>
/// The movements of a box's WOD off the machines, with codes that never change, so a plan reads the same in any language
/// and a screen can draw each station. A movement that is not here is written by hand and has no code.
/// </summary>
public static class Movements
{
    public const string Run = "run";

    public static IReadOnlyList<Movement> All { get; } =
    [
        new(Run, MovementMeasure.Distance, false),
        new("burpee", MovementMeasure.Repetitions, false),
        new("pull_up", MovementMeasure.Repetitions, false),
        new("toes_to_bar", MovementMeasure.Repetitions, false),
        new("push_up", MovementMeasure.Repetitions, false),
        new("sit_up", MovementMeasure.Repetitions, false),
        new("air_squat", MovementMeasure.Repetitions, false),
        new("lunge", MovementMeasure.Repetitions, false),
        new("box_jump", MovementMeasure.Repetitions, false),
        new("double_under", MovementMeasure.Repetitions, false),
        new("single_under", MovementMeasure.Repetitions, false),
        new("handstand_push_up", MovementMeasure.Repetitions, false),
        new("muscle_up", MovementMeasure.Repetitions, false),
        new("wall_ball", MovementMeasure.Repetitions, true),
        new("kettlebell_swing", MovementMeasure.Repetitions, true),
        new("snatch", MovementMeasure.Repetitions, true),
        new("clean", MovementMeasure.Repetitions, true),
        new("clean_and_jerk", MovementMeasure.Repetitions, true),
        new("thruster", MovementMeasure.Repetitions, true),
        new("deadlift", MovementMeasure.Repetitions, true),
        new("front_squat", MovementMeasure.Repetitions, true),
        new("overhead_squat", MovementMeasure.Repetitions, true),
        new("dumbbell_snatch", MovementMeasure.Repetitions, true),
        new("farmers_carry", MovementMeasure.Distance, true),
        new("sled_push", MovementMeasure.Distance, true),
        new("plank", MovementMeasure.Time, false),
    ];

    public static Movement? Find(string? code) => code is null ? null : All.FirstOrDefault(movement => movement.Code == code);
}
