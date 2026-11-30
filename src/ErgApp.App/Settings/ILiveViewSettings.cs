namespace ErgApp.App.Settings;

/// <summary>Whether the workout screen shows the big figures of one segment or the whole workout as a table.</summary>
public interface ILiveViewSettings
{
    bool PrefersTable { get; }

    void Choose(bool table);
}
