namespace ErgApp.Domain.Workouts;

/// <summary>How a movement is usually counted: repetitions, a distance, a time or calories.</summary>
public enum MovementMeasure
{
    Repetitions,
    Distance,
    Time,

    /// <summary>
    /// Calories on a machine that is not a Concept2 (an air bike): the athlete reads them off it and marks the
    /// station done, so the plan keeps them as a count, written in calories.
    /// </summary>
    Calories,
}

/// <summary>
/// The families a movement belongs to, to find it quickly. A movement may be in several (the sled push is HYROX, DEKA
/// and strongman) and is still one movement.
/// </summary>
public enum MovementGroup
{
    Cardio,
    Gymnastics,
    Weightlifting,
    KettlebellDumbbell,
    Strongman,
    Core,
    Hyrox,
    Deka,
}

/// <summary>
/// A movement of the catalogue: its stable code (what plans and results keep), its name as boxes say it everywhere (in
/// English), how it is counted, whether it takes a load and the families it belongs to.
/// </summary>
public sealed record Movement(string Code, string Name, MovementMeasure Measure, bool TakesLoad, IReadOnlyList<MovementGroup> Groups);

/// <summary>
/// The movements of a box's WOD off the machines, with codes that never change, so a plan reads the same in any language
/// and a screen can draw each station. HYROX and DEKA have all their stations; their machine pieces (row, SkiErg) are
/// the Concept2 machines, not movements. A movement that is not here is written by hand and has no code.
/// </summary>
public static class Movements
{
    public const string Run = "run";

    private const MovementGroup Cardio = MovementGroup.Cardio;
    private const MovementGroup Gymnastics = MovementGroup.Gymnastics;
    private const MovementGroup Lifting = MovementGroup.Weightlifting;
    private const MovementGroup Bells = MovementGroup.KettlebellDumbbell;
    private const MovementGroup Strongman = MovementGroup.Strongman;
    private const MovementGroup Core = MovementGroup.Core;
    private const MovementGroup Hyrox = MovementGroup.Hyrox;
    private const MovementGroup Deka = MovementGroup.Deka;

    private const MovementMeasure Reps = MovementMeasure.Repetitions;
    private const MovementMeasure Distance = MovementMeasure.Distance;
    private const MovementMeasure Time = MovementMeasure.Time;

    public static IReadOnlyList<Movement> All { get; } =
    [
        // Running and cardio off the machines.
        new(Run, "Run", Distance, false, [Cardio, Hyrox, Deka]),
        new("shuttle_run", "Shuttle Run", Distance, false, [Cardio]),
        new("air_bike", "Air Bike", MovementMeasure.Calories, false, [Cardio, Deka]),
        new("double_under", "Double Under", Reps, false, [Cardio, Gymnastics]),
        new("single_under", "Single Under", Reps, false, [Cardio]),
        new("jumping_jack", "Jumping Jack", Reps, false, [Cardio]),
        new("broad_jump", "Broad Jump", Reps, false, [Cardio]),
        new("bear_crawl", "Bear Crawl", Distance, false, [Cardio, Core]),
        new("battle_rope", "Battle Rope", Time, false, [Cardio]),

        // Burpees.
        new("burpee", "Burpee", Reps, false, [Gymnastics, Cardio]),
        new("burpee_over_the_bar", "Burpee Over the Bar", Reps, false, [Gymnastics]),
        new("burpee_box_jump_over", "Burpee Box Jump Over", Reps, false, [Gymnastics]),
        new("burpee_pull_up", "Burpee Pull-Up", Reps, false, [Gymnastics]),
        new("burpee_broad_jump", "Burpee Broad Jump", Distance, false, [Gymnastics, Hyrox]),
        new("ram_burpee", "RAM Burpee", Reps, true, [Deka]),

        // Gymnastics.
        new("pull_up", "Pull-Up", Reps, false, [Gymnastics]),
        new("chest_to_bar", "Chest-to-Bar Pull-Up", Reps, false, [Gymnastics]),
        new("toes_to_bar", "Toes-to-Bar", Reps, false, [Gymnastics, Core]),
        new("knees_to_elbow", "Knees-to-Elbow", Reps, false, [Gymnastics, Core]),
        new("muscle_up", "Muscle-Up", Reps, false, [Gymnastics]),
        new("bar_muscle_up", "Bar Muscle-Up", Reps, false, [Gymnastics]),
        new("push_up", "Push-Up", Reps, false, [Gymnastics]),
        new("hand_release_push_up", "Hand-Release Push-Up", Reps, false, [Gymnastics]),
        new("handstand_push_up", "Handstand Push-Up", Reps, false, [Gymnastics]),
        new("handstand_walk", "Handstand Walk", Distance, false, [Gymnastics]),
        new("wall_walk", "Wall Walk", Reps, false, [Gymnastics]),
        new("ring_dip", "Ring Dip", Reps, false, [Gymnastics]),
        new("bar_dip", "Bar Dip", Reps, false, [Gymnastics]),
        new("ring_row", "Ring Row", Reps, false, [Gymnastics]),
        new("rope_climb", "Rope Climb", Reps, false, [Gymnastics]),
        new("legless_rope_climb", "Legless Rope Climb", Reps, false, [Gymnastics]),
        new("air_squat", "Air Squat", Reps, false, [Gymnastics]),
        new("pistol", "Pistol Squat", Reps, false, [Gymnastics]),
        new("lunge", "Lunge", Reps, false, [Gymnastics]),
        new("walking_lunge", "Walking Lunge", Distance, false, [Gymnastics]),
        new("box_jump", "Box Jump", Reps, false, [Gymnastics]),
        new("box_jump_over", "Box Jump Over", Reps, false, [Gymnastics, Deka]),
        new("step_up", "Step-Up", Reps, false, [Gymnastics, Deka]),

        // Core.
        new("sit_up", "Sit-Up", Reps, false, [Core]),
        new("ghd_sit_up", "GHD Sit-Up", Reps, false, [Core]),
        new("v_up", "V-Up", Reps, false, [Core]),
        new("med_ball_sit_up_throw", "Med Ball Sit-Up Throw", Reps, true, [Core, Deka]),
        new("plank", "Plank", Time, false, [Core]),
        new("hollow_hold", "Hollow Hold", Time, false, [Core]),
        new("l_sit", "L-Sit", Time, false, [Core, Gymnastics]),

        // Weightlifting.
        new("snatch", "Snatch", Reps, true, [Lifting]),
        new("power_snatch", "Power Snatch", Reps, true, [Lifting]),
        new("hang_power_snatch", "Hang Power Snatch", Reps, true, [Lifting]),
        new("clean", "Clean", Reps, true, [Lifting]),
        new("power_clean", "Power Clean", Reps, true, [Lifting]),
        new("hang_power_clean", "Hang Power Clean", Reps, true, [Lifting]),
        new("clean_and_jerk", "Clean and Jerk", Reps, true, [Lifting]),
        new("push_jerk", "Push Jerk", Reps, true, [Lifting]),
        new("split_jerk", "Split Jerk", Reps, true, [Lifting]),
        new("push_press", "Push Press", Reps, true, [Lifting]),
        new("strict_press", "Strict Press", Reps, true, [Lifting]),
        new("thruster", "Thruster", Reps, true, [Lifting]),
        new("deadlift", "Deadlift", Reps, true, [Lifting]),
        new("sumo_deadlift_high_pull", "Sumo Deadlift High Pull", Reps, true, [Lifting]),
        new("back_squat", "Back Squat", Reps, true, [Lifting]),
        new("front_squat", "Front Squat", Reps, true, [Lifting]),
        new("overhead_squat", "Overhead Squat", Reps, true, [Lifting]),
        new("bench_press", "Bench Press", Reps, true, [Lifting]),

        // Kettlebells, dumbbells and balls.
        new("kettlebell_swing", "Kettlebell Swing", Reps, true, [Bells]),
        new("kettlebell_snatch", "Kettlebell Snatch", Reps, true, [Bells]),
        new("goblet_squat", "Goblet Squat", Reps, true, [Bells]),
        new("turkish_get_up", "Turkish Get-Up", Reps, true, [Bells]),
        new("dumbbell_snatch", "Dumbbell Snatch", Reps, true, [Bells]),
        new("dumbbell_clean", "Dumbbell Clean", Reps, true, [Bells]),
        new("dumbbell_thruster", "Dumbbell Thruster", Reps, true, [Bells]),
        new("devil_press", "Devil Press", Reps, true, [Bells]),
        new("man_maker", "Man Maker", Reps, true, [Bells]),
        new("wall_ball", "Wall Ball", Reps, true, [Bells, Hyrox]),
        new("med_ball_clean", "Med Ball Clean", Reps, true, [Bells]),
        new("dead_ball_wall_over", "Dead Ball Wall-Over", Reps, true, [Strongman, Deka]),

        // Strongman, sleds and carries.
        new("farmers_carry", "Farmers Carry", Distance, true, [Strongman, Hyrox, Deka]),
        new("sandbag_carry", "Sandbag Carry", Distance, true, [Strongman]),
        new("sandbag_lunge", "Sandbag Lunges", Distance, true, [Strongman, Hyrox]),
        new("sandbag_clean", "Sandbag Clean", Reps, true, [Strongman]),
        new("sandbag_over_shoulder", "Sandbag Over Shoulder", Reps, true, [Strongman]),
        new("ram_reverse_lunge", "RAM Alternating Reverse Lunge", Reps, true, [Strongman, Deka]),
        new("sled_push", "Sled Push", Distance, true, [Strongman, Hyrox]),
        new("sled_pull", "Sled Pull", Distance, true, [Strongman, Hyrox]),
        new("tank_push_pull", "Tank Sled Push/Pull", Distance, true, [Strongman, Deka]),
        new("yoke_carry", "Yoke Carry", Distance, true, [Strongman]),
        new("overhead_carry", "Overhead Carry", Distance, true, [Strongman]),
        new("tire_flip", "Tire Flip", Reps, false, [Strongman]),
    ];

    public static Movement? Find(string? code) => code is null ? null : All.FirstOrDefault(movement => movement.Code == code);

    /// <summary>The catalogue's movements of a family, in the catalogue's order; every movement when none is given.</summary>
    public static IReadOnlyList<Movement> Of(MovementGroup? group) => group is MovementGroup wanted ? [.. All.Where(movement => movement.Groups.Contains(wanted))] : All;
}
