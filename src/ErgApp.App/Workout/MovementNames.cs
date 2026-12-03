using ErgApp.App.Resources.Strings;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Workout;

/// <summary>
/// A movement of the catalogue as the editor offers it: its stable code and its name; or one of the Concept2 machines,
/// for the HYROX and DEKA pieces done on them.
/// </summary>
public sealed record MovementChoice(string? Code, string Name, MachineType? Machine = null)
{
    public override string ToString() => Name;
}

/// <summary>The catalogue's names: as boxes say them, in English, whatever the phone's language; the code never changes.</summary>
public static class MovementNames
{
    public static string For(string code) => code == Movements.Run ? AppResources.ActivityRun : Movements.Find(code)?.Name ?? code;

    /// <summary>A movement that is not in the catalogue: the coach writes its name.</summary>
    public static MovementChoice Own => new(null, AppResources.MovementOwn);

    public static MovementChoice Of(Movement movement)
    {
        ArgumentNullException.ThrowIfNull(movement);
        return new MovementChoice(movement.Code, For(movement.Code));
    }

    public static string GroupName(MovementGroup group) => group switch
    {
        MovementGroup.Hyrox => "HYROX",
        MovementGroup.Deka => "DEKA",
        MovementGroup.Gymnastics => AppResources.MovementGroupGymnastics,
        MovementGroup.Weightlifting => AppResources.MovementGroupWeightlifting,
        MovementGroup.KettlebellDumbbell => AppResources.MovementGroupBells,
        MovementGroup.Strongman => AppResources.MovementGroupStrongman,
        MovementGroup.Core => AppResources.MovementGroupCore,
        _ => AppResources.MovementGroupCardio,
    };
}
