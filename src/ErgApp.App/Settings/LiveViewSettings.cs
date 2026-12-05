using ErgApp.App.Workout;

namespace ErgApp.App.Settings;

public sealed class LiveViewSettings(IPreferences preferences) : ILiveViewSettings
{
    private const string TableKey = "live-view-table";
    private const string FiguresKey = "live-view-figures";

    public bool PrefersTable => preferences.Get(TableKey, false);

    public void Choose(bool table) => preferences.Set(TableKey, table);

    public IReadOnlyList<LiveFigure> Figures => LiveFigures.Read(preferences.Get<string?>(FiguresKey, null));

    public void ChooseFigures(IReadOnlyList<LiveFigure> figures)
    {
        ArgumentNullException.ThrowIfNull(figures);
        preferences.Set(FiguresKey, LiveFigures.Write(figures));
    }
}
