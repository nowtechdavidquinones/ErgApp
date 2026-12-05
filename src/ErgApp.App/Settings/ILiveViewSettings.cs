using ErgApp.App.Workout;

namespace ErgApp.App.Settings;

/// <summary>
/// Whether the workout screen shows the big figures of one segment or the whole workout as a table, and which figures
/// its cards show, in what order.
/// </summary>
public interface ILiveViewSettings
{
    bool PrefersTable { get; }

    void Choose(bool table);

    /// <summary>The cards' figures in order; all of them, as always, until the athlete chooses.</summary>
    IReadOnlyList<LiveFigure> Figures { get; }

    void ChooseFigures(IReadOnlyList<LiveFigure> figures);
}
