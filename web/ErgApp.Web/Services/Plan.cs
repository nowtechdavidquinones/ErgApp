using System.Globalization;

using ErgApp.Contracts.V1.Results;
using ErgApp.Contracts.V1.Wods;
using ErgApp.Domain.Workouts;
using ErgApp.Web.Resources;

namespace ErgApp.Web.Services;

/// <summary>A WOD's workout in a few words, as the app writes it, in the panel's language.</summary>
public static class Plan
{
    public static string Summary(WodResponse wod)
    {
        ArgumentNullException.ThrowIfNull(wod);
        return Summary(wod.Scoring, wod.TimeCapMs, wod.Segments);
    }

    public static string Summary(string scoring, int? timeCapMs, IEnumerable<WodSegmentDto> segments)
        => $"{Scoring(scoring, timeCapMs)} · {string.Join(" + ", segments.Select(Segment))}";

    public static string Scoring(string scoring, int? timeCapMs) => scoring switch
    {
        ResultScorings.Amrap => Text.Format(WebTexts.PlanAmrap, timeCapMs is int cap ? Format.Time(cap) : string.Empty).TrimEnd(),
        ResultScorings.Intervals => WebTexts.PlanIntervals,
        _ => WebTexts.PlanForTime,
    };

    public static string Segment(WodSegmentDto segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        string what = segment.Machine is string machine
            ? MachineName(machine)
            : segment.Movement is string code ? MovementName(code) : segment.Activity ?? WebTexts.PlanMovement;
        return $"{what} {Target(segment.Target, segment.TargetValue)}";
    }

    public static string Target(string target, int value) => target switch
    {
        ResultTargets.Meters => $"{value.ToString("N0", CultureInfo.CurrentCulture)} m",
        ResultTargets.Time => Format.Time(value),
        ResultTargets.Calories => Text.Format(WebTexts.PlanCalories, value),
        ResultTargets.Repetitions => $"×{value}",
        _ => string.Empty,
    };

    /// <summary>A movement of the catalogue as boxes say it (in English), except running, which is said in the panel's language as in the app.</summary>
    public static string MovementName(string code) => code == Movements.Run ? WebTexts.PlanRun : Movements.Find(code)?.Name ?? code;

    public static string MachineName(string machine) => machine switch
    {
        ResultMachines.Row => WebTexts.PlanRow,
        ResultMachines.Ski => WebTexts.PlanSki,
        ResultMachines.Bike => WebTexts.PlanBike,
        _ => machine,
    };

    public static string GroupName(MovementGroup group) => group switch
    {
        MovementGroup.Cardio => WebTexts.PlanGroupCardio,
        MovementGroup.Gymnastics => WebTexts.PlanGroupGymnastics,
        MovementGroup.Weightlifting => WebTexts.PlanGroupWeightlifting,
        MovementGroup.KettlebellDumbbell => WebTexts.PlanGroupKettlebell,
        MovementGroup.Strongman => WebTexts.PlanGroupStrongman,
        MovementGroup.Core => WebTexts.PlanGroupCore,
        MovementGroup.Hyrox => WebTexts.PlanGroupHyrox,
        MovementGroup.Deka => WebTexts.PlanGroupDeka,
        _ => group.ToString(),
    };

    public static string TargetName(string target) => target switch
    {
        ResultTargets.Meters => WebTexts.PlanTargetMeters,
        ResultTargets.Time => WebTexts.PlanTargetTime,
        ResultTargets.Calories => WebTexts.PlanTargetCalories,
        ResultTargets.Repetitions => WebTexts.PlanTargetRepetitions,
        _ => target,
    };
}
