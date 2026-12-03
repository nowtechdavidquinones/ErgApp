namespace ErgApp.App.Workout.Editor;

/// <summary>How the composer sets a machine segment's target: a pace, or a power instead.</summary>
public enum PaceMode
{
    None = 0,
    Fixed = 1,
    FromBest2K = 2,
    Watts = 3,
    FromFtp = 4,
}
