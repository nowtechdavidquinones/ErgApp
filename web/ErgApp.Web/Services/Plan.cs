using System.Globalization;

using ErgApp.Contracts.V1.Results;
using ErgApp.Contracts.V1.Wods;
using ErgApp.Domain.Workouts;

namespace ErgApp.Web.Services;

/// <summary>A WOD's workout in a few words, as the app writes it.</summary>
public static class Plan
{
    public static string Summary(WodResponse wod)
    {
        ArgumentNullException.ThrowIfNull(wod);
        string scoring = wod.Scoring switch
        {
            ResultScorings.Amrap => $"AMRAP {(wod.TimeCapMs is int cap ? Format.Time(cap) : string.Empty)}",
            ResultScorings.Intervals => "Intervalos",
            _ => "Por tiempo",
        };
        return $"{scoring} · {string.Join(" + ", wod.Segments.Select(Segment))}";
    }

    public static string Segment(WodSegmentDto segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        string what = segment.Machine switch
        {
            ResultMachines.Row => "Remo",
            ResultMachines.Ski => "Ski",
            ResultMachines.Bike => "Bici",
            _ => segment.Movement is string code ? MovementName(code) : segment.Activity ?? "Movimiento",
        };
        return $"{what} {Target(segment.Target, segment.TargetValue)}";
    }

    public static string Target(string target, int value) => target switch
    {
        ResultTargets.Meters => $"{value.ToString("N0", CultureInfo.CurrentCulture)} m",
        ResultTargets.Time => Format.Time(value),
        ResultTargets.Calories => $"{value} cal",
        ResultTargets.Repetitions => $"×{value}",
        _ => string.Empty,
    };

    /// <summary>A movement of the catalogue as boxes say it (in English), except running, which is said in Spanish as in the app.</summary>
    public static string MovementName(string code) => code == Movements.Run ? "Correr" : Movements.Find(code)?.Name ?? code;

    public static string MachineName(string machine) => machine switch
    {
        ResultMachines.Row => "Remo",
        ResultMachines.Ski => "Ski",
        ResultMachines.Bike => "Bici",
        _ => machine,
    };

    public static string GroupName(MovementGroup group) => group switch
    {
        MovementGroup.Cardio => "Cardio",
        MovementGroup.Gymnastics => "Gimnásticos",
        MovementGroup.Weightlifting => "Halterofilia",
        MovementGroup.KettlebellDumbbell => "Kettlebell y mancuerna",
        MovementGroup.Strongman => "Strongman",
        MovementGroup.Core => "Core",
        MovementGroup.Hyrox => "HYROX",
        MovementGroup.Deka => "DEKA",
        _ => group.ToString(),
    };

    public static string TargetName(string target) => target switch
    {
        ResultTargets.Meters => "Metros",
        ResultTargets.Time => "Tiempo (m:ss)",
        ResultTargets.Calories => "Calorías",
        ResultTargets.Repetitions => "Repeticiones",
        _ => target,
    };
}
