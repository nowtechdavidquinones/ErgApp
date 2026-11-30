namespace ErgApp.App.Settings;

public sealed class LiveViewSettings(IPreferences preferences) : ILiveViewSettings
{
    private const string TableKey = "live-view-table";

    public bool PrefersTable => preferences.Get(TableKey, false);

    public void Choose(bool table) => preferences.Set(TableKey, table);
}
