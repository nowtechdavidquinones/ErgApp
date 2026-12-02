using ErgApp.App.Resources.Strings;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Home;

public static class WorkoutTemplates
{
    public static IReadOnlyList<WorkoutTemplate> All =>
    [
        new(
            AppResources.Template2000RowName,
            AppResources.Template2000RowDescription,
            Plan(AppResources.Template2000RowName, new ForTimeScoring(TransitionTiming.Included), Block(1, Row(2000)))),
        new(
            AppResources.TemplateThreeMachinesName,
            AppResources.TemplateThreeMachinesDescription,
            Plan(AppResources.TemplateThreeMachinesName, new ForTimeScoring(TransitionTiming.Included), Block(2, Ski(500), Row(500), Bike(1000)))),
        new(
            AppResources.TemplateAmrapName,
            AppResources.TemplateAmrapDescription,
            Plan(AppResources.TemplateAmrapName, new AmrapScoring(TimeSpan.FromMinutes(12)), Block(1, BikeCalories(15), Row(250), SkiCalories(15)))),
        new(
            AppResources.TemplateRunRowName,
            AppResources.TemplateRunRowDescription,
            Plan(AppResources.TemplateRunRowName, new ForTimeScoring(TransitionTiming.Included), Block(3, Run(400), Row(500)))),
        new(
            AppResources.TemplateThirtyThirtyName,
            AppResources.TemplateThirtyThirtyDescription,
            Plan(AppResources.TemplateThirtyThirtyName, new IntervalsScoring(), Block(8, RowFor(TimeSpan.FromSeconds(30), rest: TimeSpan.FromSeconds(30))))),
    ];

    private static WorkoutPlan Plan(string name, WorkoutScoring scoring, params WorkoutBlock[] blocks)
    {
        return new WorkoutPlan(WorkoutPlanId.New(), name, blocks, scoring);
    }

    private static WorkoutBlock Block(int rounds, params WorkoutSegment[] segments) => new(segments, rounds);

    private static WorkoutSegment Row(int meters) => new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(meters)));

    private static WorkoutSegment RowFor(TimeSpan time, TimeSpan rest) => new(MachineType.RowErg, new TimeTarget(time), rest);

    private static WorkoutSegment Ski(int meters) => new(MachineType.SkiErg, new DistanceTarget(Distance.FromMeters(meters)));

    private static WorkoutSegment Bike(int meters) => new(MachineType.BikeErg, new DistanceTarget(Distance.FromMeters(meters)));

    private static WorkoutSegment BikeCalories(int calories) => new(MachineType.BikeErg, new CaloriesTarget(calories));

    private static WorkoutSegment SkiCalories(int calories) => new(MachineType.SkiErg, new CaloriesTarget(calories));

    private static WorkoutSegment Run(int meters) => new(new ManualActivity(AppResources.ActivityRun, Movements.Run), new DistanceTarget(Distance.FromMeters(meters)));
}
