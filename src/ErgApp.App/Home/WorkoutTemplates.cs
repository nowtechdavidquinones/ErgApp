using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Home;

public static class WorkoutTemplates
{
    public static IReadOnlyList<WorkoutTemplate> All { get; } =
    [
        new(
            "2000 m remo",
            "La prueba clásica: 2 km de remo a tope.",
            Plan("2000 m remo", new ForTimeScoring(TransitionTiming.Included), Block(1, Row(2000)))),
        new(
            "Tres máquinas",
            "2 vueltas: 500 ski, 500 remo y 1000 bici.",
            Plan("Tres máquinas", new ForTimeScoring(TransitionTiming.Included), Block(2, Ski(500), Row(500), Bike(1000)))),
        new(
            "AMRAP 12",
            "12 min: 15 cal bici, 250 m remo y 15 cal ski.",
            Plan("AMRAP 12", new AmrapScoring(TimeSpan.FromMinutes(12)), Block(1, BikeCalories(15), Row(250), SkiCalories(15)))),
        new(
            "Correr y remar",
            "3 vueltas: 400 m corriendo y 500 m de remo.",
            Plan("Correr y remar", new ForTimeScoring(TransitionTiming.Included), Block(3, Run(400), Row(500)))),
    ];

    private static WorkoutPlan Plan(string name, WorkoutScoring scoring, params WorkoutBlock[] blocks)
    {
        return new WorkoutPlan(WorkoutPlanId.New(), name, blocks, scoring);
    }

    private static WorkoutBlock Block(int rounds, params WorkoutSegment[] segments) => new(segments, rounds);

    private static WorkoutSegment Row(int meters) => new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(meters)));

    private static WorkoutSegment Ski(int meters) => new(MachineType.SkiErg, new DistanceTarget(Distance.FromMeters(meters)));

    private static WorkoutSegment Bike(int meters) => new(MachineType.BikeErg, new DistanceTarget(Distance.FromMeters(meters)));

    private static WorkoutSegment BikeCalories(int calories) => new(MachineType.BikeErg, new CaloriesTarget(calories));

    private static WorkoutSegment SkiCalories(int calories) => new(MachineType.SkiErg, new CaloriesTarget(calories));

    private static WorkoutSegment Run(int meters) => new(new ManualActivity("Correr"), new DistanceTarget(Distance.FromMeters(meters)));
}
