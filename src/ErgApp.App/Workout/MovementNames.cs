using ErgApp.App.Resources.Strings;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Workout;

/// <summary>A movement of the catalogue as the editor offers it: its stable code and its name in the phone's language.</summary>
public sealed record MovementChoice(string? Code, string Name)
{
    public override string ToString() => Name;
}

/// <summary>The catalogue's movements in the phone's language; the code stays the same in every language.</summary>
public static class MovementNames
{
    public static string For(string code) => code switch
    {
        Movements.Run => AppResources.ActivityRun,
        "burpee" => AppResources.MovementBurpee,
        "pull_up" => AppResources.MovementPullUp,
        "toes_to_bar" => AppResources.MovementToesToBar,
        "push_up" => AppResources.MovementPushUp,
        "sit_up" => AppResources.MovementSitUp,
        "air_squat" => AppResources.MovementAirSquat,
        "lunge" => AppResources.MovementLunge,
        "box_jump" => AppResources.MovementBoxJump,
        "double_under" => AppResources.MovementDoubleUnder,
        "single_under" => AppResources.MovementSingleUnder,
        "handstand_push_up" => AppResources.MovementHandstandPushUp,
        "muscle_up" => AppResources.MovementMuscleUp,
        "wall_ball" => AppResources.MovementWallBall,
        "kettlebell_swing" => AppResources.MovementKettlebellSwing,
        "snatch" => AppResources.MovementSnatch,
        "clean" => AppResources.MovementClean,
        "clean_and_jerk" => AppResources.MovementCleanAndJerk,
        "thruster" => AppResources.MovementThruster,
        "deadlift" => AppResources.MovementDeadlift,
        "front_squat" => AppResources.MovementFrontSquat,
        "overhead_squat" => AppResources.MovementOverheadSquat,
        "dumbbell_snatch" => AppResources.MovementDumbbellSnatch,
        "farmers_carry" => AppResources.MovementFarmersCarry,
        "sled_push" => AppResources.MovementSledPush,
        "plank" => AppResources.MovementPlank,
        _ => code,
    };

    /// <summary>What the editor's list offers: first «not in the list», then the catalogue (the run has a button of its own).</summary>
    public static IReadOnlyList<MovementChoice> Choices() =>
    [
        new(null, AppResources.MovementOwn),
        .. Movements.All.Where(movement => movement.Code != Movements.Run).Select(movement => new MovementChoice(movement.Code, For(movement.Code))),
    ];
}
